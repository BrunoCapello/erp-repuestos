using ErpRepuestos.Domain.Tesoreria;
using System.Net.Http.Json;
using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Domain.Clientes;
using ErpRepuestos.Domain.Configuracion;
using ErpRepuestos.Domain.Inventario;
using ErpRepuestos.Infrastructure;
using ErpRepuestos.Infrastructure.Auditoria;
using ErpRepuestos.Infrastructure.Migracion;
using ErpRepuestos.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ErpRepuestos.Tests;

/// <summary>El importador desde el sistema anterior, con datos inventados.</summary>
public sealed class MigracionPruebas(BaseDeDatosDePrueba bd) : IClassFixture<BaseDeDatosDePrueba>, IAsyncLifetime
{
    private ApiDePrueba api = null!;
    private HttpClient admin = null!;
    private ServiceProvider servicios = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        // La API crea la base (migraciones y depósito central), como en una instalación real.
        api = new ApiDePrueba(bd.CadenaConexion);
        admin = await api.ComoAdminAsync();
        var coleccion = new ServiceCollection();
        coleccion.AgregarInfraestructura(bd.CadenaConexion);
        coleccion.AddScoped<IUsuarioActual, UsuarioSistema>();
        servicios = coleccion.BuildServiceProvider();
    }

    public async ValueTask DisposeAsync()
    {
        await servicios.DisposeAsync();
        await api.DisposeAsync();
    }

    private static ArticuloOrigen A(string codigo, string descripcion, decimal stock = 0, string? ubicacion = null, bool activo = true,
        Moneda moneda = Moneda.Pesos, decimal costo = 100, decimal? margen = 50) =>
        new(codigo, descripcion, "FRENOS", "MARCA UNO", moneda, costo, margen, margen / 2, activo, true, 0, stock, ubicacion, margen * 0.8m);

    [Fact]
    public async Task Importa_articulos_clasificaciones_stock_y_cotizacion_y_se_puede_repetir()
    {
        // Rubro y marca propios: las pruebas comparten la base y corren en cualquier orden.
        static ArticuloOrigen Propio(ArticuloOrigen a) => a with { Rubro = "CUBIERTAS", Marca = "MARCA NUEVA" };
        var datos = new DatosOrigen(
        [
            Propio(A("7001", "Cubierta  delantera   2.75-18", stock: 12)) with
            {
                DescuentoMaximoPublico = 17, DescuentoMaximoMayorista = 3, DescuentoMaximoMecanicos = 0,
            },
            Propio(A("7002", "Cámara 300-17", stock: 4.5m, moneda: Moneda.Dolares, costo: 1.234567m, margen: 140)),
            Propio(A("7003", "Artículo viejo", activo: false)),
        ], 1500);

        var simulado = await Importar(datos, new OpcionesMigracion(Simular: true));
        Assert.Equal(3, simulado.ArticulosNuevos);
        await using (var alcance = servicios.CreateAsyncScope())
        {
            Assert.False(await Contexto(alcance).Articulos.AnyAsync(a => a.Codigo == "7001", Ct));
        }

        var informe = await Importar(datos, new OpcionesMigracion());
        Assert.Equal((3, 1, 1, 2, true), (informe.ArticulosNuevos, informe.RubrosNuevos, informe.MarcasNuevas, informe.AjustesDeStock, informe.CotizacionCargada));

        await using (var alcance = servicios.CreateAsyncScope())
        {
            var contexto = Contexto(alcance);
            var cubierta = await contexto.Articulos.Include(a => a.Rubro).Include(a => a.Marca).SingleAsync(a => a.Codigo == "7001", Ct);
            Assert.Equal("Cubierta delantera 2.75-18", cubierta.Descripcion);
            Assert.Equal(("CUBIERTAS", "MARCA NUEVA", 50m, 25m, 40m), (cubierta.Rubro!.Nombre, cubierta.Marca!.Nombre, cubierta.MargenPublico!.Value, cubierta.MargenMayorista!.Value, cubierta.MargenMecanicos!.Value));
            var camara = await contexto.Articulos.SingleAsync(a => a.Codigo == "7002", Ct);
            Assert.Equal((Moneda.Dolares, 1.2346m), (camara.MonedaCosto, camara.Costo));
            Assert.False((await contexto.Articulos.SingleAsync(a => a.Codigo == "7003", Ct)).Activo);
            Assert.Equal(12m, (await contexto.Stock.SingleAsync(s => s.ArticuloId == cubierta.Id, Ct)).Cantidad);
            var movimiento = await contexto.MovimientosStock.SingleAsync(m => m.ArticuloId == camara.Id, Ct);
            Assert.Equal((MotivoMovimientoStock.SaldoInicial, 4.5m), (movimiento.Motivo, movimiento.StockNuevo));
            Assert.Equal(1851.9m, movimiento.CostoUnitario); // 1,2346 US$ × 1500

            // En Flexxus un tope en 0 es "sin tope": no se traba la venta.
            Assert.Equal((17m, 3m, (decimal?)null),
                (cubierta.DescuentoMaximoPublico, cubierta.DescuentoMaximoMayorista, cubierta.DescuentoMaximoMecanicos));
        }

        // Volver a correrlo no cambia nada; si cambió el stock en el origen, se ajusta solo la diferencia.
        var repetido = await Importar(datos, new OpcionesMigracion());
        Assert.Equal((0, 0, 3, 0, false), (repetido.ArticulosNuevos, repetido.ArticulosActualizados, repetido.ArticulosSinCambios, repetido.AjustesDeStock, repetido.CotizacionCargada));
        var conCambios = await Importar(datos with { Articulos = [Propio(A("7001", "Cubierta delantera 2.75-18", stock: 10)), datos.Articulos[1], datos.Articulos[2]] }, new OpcionesMigracion());
        Assert.Equal(1, conCambios.AjustesDeStock);
    }

    [Fact]
    public async Task Los_codigos_con_cero_adelante_quedan_tal_cual_y_se_trae_la_ubicacion()
    {
        var datos = new DatosOrigen(
        [
            A("08100", "Lubricante de cadena", stock: 3, ubicacion: "10d"),
            A("8100", "Kit de plásticos", ubicacion: "-"),
            A("8100", "Repetido en el origen"),
            A("81X", "Código inválido"),
        ], null);

        var informe = await Importar(datos, new OpcionesMigracion());

        Assert.Equal(2, informe.ArticulosNuevos);
        Assert.Equal(2, informe.Avisos.Count);
        await using (var alcance = servicios.CreateAsyncScope())
        {
            var contexto = Contexto(alcance);
            var lubricante = await contexto.Articulos.SingleAsync(a => a.Codigo == "08100", Ct);
            var kit = await contexto.Articulos.SingleAsync(a => a.Codigo == "8100", Ct);
            Assert.Equal(("Lubricante de cadena", "10D", 8100L), (lubricante.Descripcion, lubricante.Ubicacion, lubricante.CodigoNumero));
            Assert.Equal(("Kit de plásticos", null), (kit.Descripcion, kit.Ubicacion));
        }

        // Cada uno se encuentra por su código exacto.
        var porCodigo = await admin.GetFromJsonAsync<ArticuloDto>("/articulos/codigo/08100", Ct);
        Assert.Equal("Lubricante de cadena", porCodigo!.Descripcion);
        Assert.Contains("10D", (await admin.GetFromJsonAsync<List<string>>("/articulos/ubicaciones", Ct))!);

        var repetido = await Importar(datos, new OpcionesMigracion());
        Assert.Equal((0, 2), (repetido.ArticulosNuevos, repetido.ArticulosSinCambios));
    }

    [Fact]
    public async Task Importa_clientes_con_ceros_adelante_cuit_y_lista()
    {
        ClienteOrigen C(string codigo, string razon, string? cuit, ListaPrecio lista, decimal recargo = 0) =>
            new(codigo, razon, null, cuit, CondicionIva.Monotributo, "Calle 1", "Ciudad", "Provincia", "1000", "11 0000-0000", null,
                lista, 0, recargo, true, 50_000, null, true);
        var datos = new DatosOrigen([], null,
        [
            C("0944", "Taller con cero", "20-12345678-6", ListaPrecio.Mayorista),
            C("944", "Taller sin cero", "20123456787", ListaPrecio.Mayorista, recargo: 5),
            C("945", "Mostrador", null, ListaPrecio.Publico) with
            {
                Documento = "20111222", IngresosBrutos = "-", Zona = "NORTE", Transporte = "NUEVO TRANSPORTE", UltimaCompra = new DateOnly(2026, 3, 4),
            },
            C("946", "Taller mecánico", null, ListaPrecio.Mecanicos),
        ]);

        var informe = await Importar(datos, new OpcionesMigracion());

        Assert.Equal(4, informe.ClientesNuevos);
        Assert.Contains(informe.Avisos, a => a.Contains("CUIT del cliente 944"));
        await using (var alcance = servicios.CreateAsyncScope())
        {
            var contexto = Contexto(alcance);
            var conCero = await contexto.Clientes.SingleAsync(c => c.Codigo == "0944", Ct);
            var sinCero = await contexto.Clientes.SingleAsync(c => c.Codigo == "944", Ct);
            Assert.Equal(("20123456786", ListaPrecio.Mayorista, 50_000m), (conCero.Cuit, conCero.Lista, conCero.LimiteCredito));
            var mostrador = await contexto.Clientes.SingleAsync(c => c.Codigo == "945", Ct);
            Assert.Equal(("20111222", null, "NORTE", null, new DateOnly(2026, 3, 4)),
                (mostrador.Documento, mostrador.IngresosBrutos, mostrador.Zona, mostrador.Transporte, mostrador.UltimaCompraAnterior));
            Assert.Equal(["NORTE"], await contexto.TablasAuxiliares.Where(t => t.Tipo == TipoTabla.Zona).Select(t => t.Nombre).ToListAsync(Ct));
            Assert.Equal((null, 5m), (sinCero.Cuit, sinCero.Recargo));
            Assert.Equal(ListaPrecio.Mecanicos, (await contexto.Clientes.SingleAsync(c => c.Codigo == "946", Ct)).Lista);
        }

        var repetido = await Importar(datos, new OpcionesMigracion());
        Assert.Equal((0, 0, 4), (repetido.ClientesNuevos, repetido.ClientesActualizados, repetido.ClientesSinCambios));
    }

    [Fact]
    public async Task Importa_proveedores_y_repetir_no_los_duplica()
    {
        ProveedorOrigen P(string codigo, string razon, string? cuit) => new(codigo, razon, null, cuit, CondicionIva.ResponsableInscripto, "901-1", "Calle 2", "Ciudad",
            "Provincia", "1000", "11 0000-0000", null, true, 0, 0, 0, null, true);
        var datos = new DatosOrigen([], null, null, [P("00121", "Distribuidora Demo", "20-12345678-6"), P("122", "Con CUIT mal", "20123456787"), P("122", "Repetido", null)]);

        var informe = await Importar(datos, new OpcionesMigracion());

        Assert.Equal(2, informe.ProveedoresNuevos);
        Assert.Contains(informe.Avisos, a => a.Contains("CUIT del proveedor 122"));
        Assert.Contains(informe.Avisos, a => a.Contains("\"Repetido\""));
        await using (var alcance = servicios.CreateAsyncScope())
        {
            var p = await Contexto(alcance).Proveedores.SingleAsync(x => x.Codigo == "00121", Ct);
            Assert.Equal(("20123456786", (int?)null, (decimal?)null), (p.Cuit, p.DiasVencimiento, p.LimiteCredito));
        }

        var repetido = await Importar(datos, new OpcionesMigracion());
        Assert.Equal((0, 0, 2), (repetido.ProveedoresNuevos, repetido.ProveedoresActualizados, repetido.ProveedoresSinCambios));
    }

    [Fact]
    public async Task Une_los_articulos_con_sus_proveedores_y_repetir_no_pisa_lo_cargado_a_mano()
    {
        ProveedorOrigen P(string codigo) => new(codigo, "Proveedor " + codigo, null, null, CondicionIva.ResponsableInscripto, null, null, null, null, null, null, null, true, 0, 0, 0, null, true);
        var datos = new DatosOrigen([A("9501", "Con proveedor")], null, null, [P("701"), P("702")],
        [
            new("9501", "701", "AB-1", null, 12.5m, true, new DateOnly(2026, 2, 1)),
            new("9501", "701", null, new DateOnly(2026, 3, 5)), // el mismo, visto en una compra
            new("9501", "702", null, new DateOnly(2025, 1, 2), 900, false, new DateOnly(2025, 1, 2)),
            new("9999", "701", "nada", null), // el artículo no se importó
        ]);
        var informe = await Importar(datos, new OpcionesMigracion());
        Assert.Equal((2, 0, 0), (informe.VinculosNuevos, informe.VinculosActualizados, informe.VinculosSinCambios));
        await using (var alcance = servicios.CreateAsyncScope())
        {
            var contexto = Contexto(alcance);
            var vinculos = await contexto.ArticulosProveedor.Include(v => v.Proveedor).Where(v => v.Articulo!.Codigo == "9501").OrderBy(v => v.Proveedor!.Codigo).ToListAsync(Ct);
            Assert.Equal(("AB-1", new DateOnly(2026, 3, 5)), (vinculos[0].CodigoArticulo, vinculos[0].UltimoIngresoAnterior));
            Assert.Equal((12.5m, Moneda.Dolares, new DateOnly(2026, 2, 1)), (vinculos[0].Precio, vinculos[0].MonedaPrecio, vinculos[0].VigenciaPrecio));
            vinculos[1].CodigoArticulo = "A MANO";
            vinculos[1].PonerPrecio(1100, Moneda.Pesos, new DateOnly(2026, 1, 1)); // más nuevo que el del backup
            await contexto.SaveChangesAsync(Ct);
        }

        informe = await Importar(datos, new OpcionesMigracion());
        Assert.Equal((0, 0, 2), (informe.VinculosNuevos, informe.VinculosActualizados, informe.VinculosSinCambios));
        await using (var alcance = servicios.CreateAsyncScope())
        {
            Assert.True(await Contexto(alcance).ArticulosProveedor.AnyAsync(v => v.CodigoArticulo == "A MANO" && v.Precio == 1100, Ct));
        }
    }

    [Fact]
    public async Task Con_tramos_no_copia_los_margenes()
    {
        await Importar(new DatosOrigen([A("9001", "Sin margen propio", margen: 80)], null), new OpcionesMigracion(UsarMargenesDeOrigen: false));

        await using var alcance = servicios.CreateAsyncScope();
        var articulo = await Contexto(alcance).Articulos.SingleAsync(a => a.Codigo == "9001", Ct);
        Assert.Null(articulo.MargenPublico);
        Assert.Null(articulo.MargenMayorista);
        Assert.Null(articulo.MargenMecanicos);
    }

    private async Task<InformeMigracion> Importar(DatosOrigen datos, OpcionesMigracion opciones)
    {
        await using var alcance = servicios.CreateAsyncScope();
        return await alcance.ServiceProvider.GetRequiredService<ServicioMigracion>().ImportarAsync(datos, opciones, Ct);
    }

    private static ErpDbContext Contexto(AsyncServiceScope alcance) => alcance.ServiceProvider.GetRequiredService<ErpDbContext>();

    [Fact]
    public async Task Los_bancos_y_las_sucursales_se_agregan_sin_pisar_lo_cargado()
    {
        await using var alcance = servicios.CreateAsyncScope();
        var servicio = alcance.ServiceProvider.GetRequiredService<ServicioMigracionBancos>();
        var contexto = Contexto(alcance);
        contexto.TablasAuxiliares.Add(new ItemTabla { Tipo = TipoTabla.Banco, Codigo = "801", Nombre = "Con nombre propio" });
        contexto.TablasAuxiliares.Add(new ItemTabla { Tipo = TipoTabla.Banco, Nombre = "Sin numero" });
        await contexto.SaveChangesAsync(Ct);
        var origen = new BancosOrigen(
            [new("801", "NOMBRE VIEJO"), new("802", "SIN NUMERO"), new("803", "FUSIONADO"), new("804", "FUSIONADO"), new("", "SIN CODIGO")],
            [new("801", "  7", "PUERTO", "CALLE 1", ""), new("801", "007", "REPETIDA", null, null), new("803", "1", "", null, null), new("899", "001", "HUERFANA", null, null)]);

        Assert.Equal((2, 1), (await servicio.ImportarAsync(origen, simular: true, Ct)) is var s ? (s.BancosNuevos, s.SucursalesNuevas) : default);
        Assert.False(await contexto.TablasAuxiliares.AnyAsync(t => t.Codigo == "803", Ct));

        var informe = await servicio.ImportarAsync(origen, simular: false, Ct);
        Assert.Equal((2, 2, 1, 1, 3), (informe.BancosNuevos, informe.BancosYaCargados, informe.SucursalesNuevas, informe.SucursalesYaCargadas, informe.Avisos.Count));
        Assert.Equal(["801 Con nombre propio", "802 Sin numero", "803 FUSIONADO", "804 FUSIONADO (804)"],
            await contexto.TablasAuxiliares.Where(t => t.Codigo!.StartsWith("80") && t.Tipo == TipoTabla.Banco).OrderBy(t => t.Codigo).Select(t => t.Codigo + " " + t.Nombre).ToListAsync(Ct));
        Assert.Equal("007 PUERTO", await contexto.SucursalesBancos.Where(x => x.Banco!.Codigo!.StartsWith("80")).Select(x => x.Codigo + " " + x.Nombre).SingleAsync(Ct));
        Assert.Equal((0, 0), (await servicio.ImportarAsync(origen, simular: false, Ct)) is var otra ? (otra.BancosNuevos, otra.SucursalesNuevas) : default);
    }

    [Fact]
    public async Task Las_cuentas_propias_se_agregan_una_sola_vez_con_el_nombre_del_banco()
    {
        await using var alcance = servicios.CreateAsyncScope();
        var servicio = alcance.ServiceProvider.GetRequiredService<ServicioMigracionBancos>();
        var contexto = Contexto(alcance);
        contexto.CuentasBancarias.Add(new CuentaBancaria { Banco = "Otro nombre", Nombre = "La de siempre", Numero = "555-1/0" });
        await contexto.SaveChangesAsync(Ct);
        var origen = new BancosOrigen([new("901", "BANCO UNO"), new("902", "BILLETERA")], [new("901", "7", "PUERTO", null, null)],
        [
            new("901", "7", "100-1", null, "0001", false, true), new("901", null, "100-2", null, null, true, false),
            new("902", null, "200", null, null, false, false), new("902", null, "5551-0", null, null, false, false), new("999", null, "300", null, null, false, false),
        ]);

        Assert.Equal((3, 1), (await servicio.ImportarAsync(origen, simular: true, Ct)) is var s ? (s.CuentasNuevas, s.CuentasYaCargadas) : default);
        Assert.Equal(1, await contexto.CuentasBancarias.CountAsync(Ct));

        var informe = await servicio.ImportarAsync(origen, simular: false, Ct);
        Assert.Equal((3, 1, 1), (informe.CuentasNuevas, informe.CuentasYaCargadas, informe.Avisos.Count));
        Assert.Equal(["BANCO UNO|100-1|PUERTO|Pesos|True", "BANCO UNO 100-2|100-2||Dolares|False", "BILLETERA|200||Pesos|False", "La de siempre|555-1/0||Pesos|False"],
            (await contexto.CuentasBancarias.AsNoTracking().ToListAsync(Ct)).OrderBy(c => c.Nombre, StringComparer.Ordinal).Select(c => $"{c.Nombre}|{c.Numero}|{c.Sucursal}|{c.Moneda}|{c.EmiteCheques}"));
        Assert.Equal((0, 4), (await servicio.ImportarAsync(origen, simular: false, Ct)) is var otra ? (otra.CuentasNuevas, otra.CuentasYaCargadas) : default);
    }

    [Fact]
    public async Task Las_fotos_se_toman_de_una_carpeta_y_solo_las_de_algun_articulo()
    {
        var origen = new DatosOrigen([A("6100", "Filtro con foto enlazada"), A("6095", "Filtro sin foto"), A("6200", "Lampara por nombre"), A("6300", "Foto rota")], null);
        await using var alcance = servicios.CreateAsyncScope();
        await alcance.ServiceProvider.GetRequiredService<ServicioMigracion>().ImportarAsync(origen, new OpcionesMigracion(true, Simular: false), Ct);
        var servicio = alcance.ServiceProvider.GetRequiredService<ServicioMigracionFotos>();

        var carpeta = Directory.CreateTempSubdirectory("fotos-prueba").FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(carpeta, "sub"));
            using var imagen = new SkiaSharp.SKBitmap(2000, 1000);
            var jpg = imagen.Encode(SkiaSharp.SKEncodedImageFormat.Jpeg, 80).ToArray();
            foreach (var nombre in new[] { "6095 Filtro.JPG", "sub/6200 - Lampara.jpg", "6999 No existe.jpg", "Local del negocio.jpg" })
            {
                await File.WriteAllBytesAsync(Path.Combine(carpeta, nombre), jpg, Ct);
            }

            await File.WriteAllTextAsync(Path.Combine(carpeta, "6300.jpg"), "no es una imagen", Ct);
            // La foto que se llama 6095 está enlazada a 6100: no se le da a 6095.
            FotoOrigen[] enlazadas = [new("6100", @"\\SERVIDOR\Fotos\6095 filtro.jpg"), new("6200", @"\\SERVIDOR\Fotos\perdida.jpg")];
            Task<InformeFotos> Importar(bool simular, bool porNombre = true) =>
                servicio.ImportarAsync(carpeta, enlazadas, new OpcionesFotos(porNombre, simular), Client.Servicios.Fotos.Preparar, ct: Ct);

            Assert.Equal("6100", Assert.Single((await Importar(simular: true, porNombre: false)).Elegidas).Codigo);
            var simulacion = await Importar(simular: true);
            Assert.Equal((5, 3), (simulacion.Archivos, simulacion.Elegidas.Count));

            var informe = await Importar(simular: false);
            Assert.Equal([("6100", true), ("6200", false)], informe.Elegidas.Select(e => (e.Codigo, e.Enlazada)));
            Assert.Equal("6300", Assert.Single(informe.Fallidas).Codigo);
            Assert.Equal("6200", Assert.Single(informe.NoEncontradas).Codigo);

            var contexto = alcance.ServiceProvider.GetRequiredService<ErpDbContext>();
            var foto = await contexto.FotosArticulo.AsNoTracking().SingleAsync(f => contexto.Articulos.Any(a => a.Id == f.ArticuloId && a.Codigo == "6100"), Ct);
            using var guardada = SkiaSharp.SKBitmap.Decode(foto.Datos);
            Assert.Equal((1200, 600), (guardada.Width, guardada.Height));

            // De nuevo: las que ya están no se tocan.
            var segunda = await Importar(simular: false);
            Assert.Equal((0, 2), (segunda.Elegidas.Count, segunda.YaTenian));
        }
        finally
        {
            Directory.Delete(carpeta, recursive: true);
        }
    }
}
