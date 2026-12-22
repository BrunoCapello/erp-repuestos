using System.Net;
using System.Net.Http.Json;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;
using ErpRepuestos.Contratos.Compras;
using ErpRepuestos.Contratos.Ventas;

namespace ErpRepuestos.Tests;

/// <summary>Libros IVA: solo facturas en blanco, con cada impuesto en su columna y las notas de crédito restando.</summary>
public sealed class LibroIvaPruebas(BaseDeDatosDePrueba bd) : PruebasConApi(bd)
{
    private static readonly DateOnly Hoy = DateOnly.FromDateTime(DateTime.Now);

    private static long numero = 500;

    private static void Cuadra(ImportesIvaDto i) =>
        Assert.Equal(i.Total, i.Neto + i.Exento + i.Iva + i.ImpuestosInternos + i.Percepciones + i.Otros);

    [Fact]
    public async Task Ventas_lleva_facturas_y_notas_pero_no_presupuestos()
    {
        var general = await ArticuloAsync("Piñón libro IVA");
        var reducida = await ArticuloAsync("Corona libro IVA", iva: "Reducida");
        var cliente = await ClienteAsync("Cliente libro IVA");
        await ConfirmarAsync(new NuevoComprobanteDto("Factura", cliente.Id, [new(general.Id, 2), new(reducida.Id, 1)], [Efectivo(7050)]));
        await ConfirmarAsync(new NuevoComprobanteDto("NotaCredito", cliente.Id, [new(general.Id, -1)], [Efectivo(-2420)]));
        var negro = await EnModoAsync("Negro");
        await ConfirmarAsync(new NuevoComprobanteDto("Factura", cliente.Id, [new(general.Id, 1)], [Efectivo(2420)]), negro);

        var ruta = $"/ventas/libro-iva?codigo={cliente.Codigo}";
        var libro = await LeerAsync<LibroIvaDto>(ruta);
        Assert.Equal(["FB", "NCB"], libro.Renglones.Select(r => r.Tipo));
        Assert.All(libro.Renglones, r => Cuadra(r.Importes));
        Assert.Equal((4000m, 420m, 210m, 4630m), (libro.Totales.Neto, libro.Totales.Iva21, libro.Totales.Iva105, libro.Totales.Total));
        Assert.Equal([("IVA 21 %", 2000m, 420m), ("IVA 10,5 %", 2000m, 210m)], libro.PorAlicuota.Select(a => (a.Nombre, a.Neto, a.Iva)));
        Assert.Equal([("Factura B", 1), ("Nota de crédito B", 1)], libro.PorComprobante.Select(c => (c.Nombre, c.Cantidad ?? 0)));

        // En gris se ve lo mismo (los presupuestos nunca entran); en negro, nada.
        Assert.Equal(4630m, (await LeerAsync<LibroIvaDto>(ruta, await EnModoAsync("Gris"))).Totales.Total);
        Assert.Empty((await LeerAsync<LibroIvaDto>(ruta, negro)).Renglones);

        // Filtros.
        Assert.Equal("NCB", Assert.Single((await LeerAsync<LibroIvaDto>(ruta + "&tipo=NotaCredito")).Renglones).Tipo);
        Assert.Empty((await LeerAsync<LibroIvaDto>(ruta + "&letra=A")).Renglones);
        Assert.Empty((await LeerAsync<LibroIvaDto>(ruta + "&condicion=CuentaCorriente")).Renglones);
        Assert.Empty((await LeerAsync<LibroIvaDto>(ruta + "&provincia=Mendoza")).Renglones);
        Assert.Equal(2, (await LeerAsync<LibroIvaDto>(ruta + "&vendedor=admin")).Renglones.Count);
        Assert.Empty((await LeerAsync<LibroIvaDto>(ruta + $"&hasta={Hoy.AddDays(-40):yyyy-MM-dd}&desde={Hoy.AddDays(-60):yyyy-MM-dd}")).Renglones);
    }

    [Fact]
    public async Task Compras_va_por_fecha_imputable_en_pesos_y_con_percepciones()
    {
        var p = await EnviarAsync<ProveedorDto>("/proveedores", new GuardarProveedorDto(null, "Proveedor libro IVA", null, null, "ConsumidorFinal"));
        NuevaCompraDto Compra(string tipo, string letra, params NuevoItemCompraDto[] items) => new(tipo, p.Id, items, letra, 4, Interlocked.Increment(ref numero));
        async Task<CompraDto> Grabar(NuevaCompraDto c) => await EnviarAsync<CompraDto>("/compras/comprobantes", c);

        await Grabar(Compra("Factura", "A", new(null, "Repuestos", 10, 100), new(null, "Luz", 1, 200, PorcentajeIva: 27)) with { PercepcionIibb = 30, PercepcionIva = 15 });
        await Grabar(Compra("Factura", "A", new NuevoItemCompraDto(null, "Importado", 1, 33.33m, PorcentajeIva: 10.5m)) with { Moneda = "Dolares", Cotizacion = 1333.33m });
        await Grabar(Compra("Factura", "C", new NuevoItemCompraDto(null, "Monotributista", 1, 500)));
        await Grabar(Compra("OrdenCompra", "X", new NuevoItemCompraDto(null, "Pedido", 1, 999)));
        var anterior = await Grabar(Compra("Factura", "A", new NuevoItemCompraDto(null, "Del mes anterior", 1, 700)) with { FechaImputable = Hoy.AddDays(-45) });

        var ruta = $"/compras/libro-iva?codigo={p.Codigo}&desde={Hoy.AddDays(-5):yyyy-MM-dd}&hasta={Hoy:yyyy-MM-dd}";
        var libro = await LeerAsync<LibroIvaDto>(ruta);
        Assert.Equal(3, libro.Renglones.Count);
        Assert.All(libro.Renglones, r => Cuadra(r.Importes));
        Assert.All(libro.Renglones, r => Assert.InRange(r.Importes.Otros, -0.02m, 0.02m));
        var primera = libro.Renglones.Single(r => r.Importes.PercepcionIibb != 0).Importes;
        Assert.Equal((1200m, 210m, 54m, 15m, 30m, 1509m), (primera.Neto, primera.Iva21, primera.Iva27, primera.PercepcionIva, primera.PercepcionIibb, primera.Total));
        var dolares = libro.Renglones.Single(r => r.Importes.Iva105 != 0).Importes;
        Assert.Equal(44439.89m, dolares.Neto);
        Assert.Equal((500m, 0m), (libro.Renglones.Single(r => r.Tipo == "FC").Importes.Exento, libro.Renglones.Single(r => r.Tipo == "FC").Importes.Iva));
        Assert.Contains(libro.PorAlicuota, a => a.Nombre == "Exento o sin discriminar" && a.Neto == 500);

        // La otra se toma en su mes imputable.
        var otroMes = await LeerAsync<LibroIvaDto>($"/compras/libro-iva?codigo={p.Codigo}&desde={Hoy.AddDays(-50):yyyy-MM-dd}&hasta={Hoy.AddDays(-40):yyyy-MM-dd}");
        Assert.Equal(anterior.Id, Assert.Single(otroMes.Renglones).Id);
    }

    [Fact]
    public async Task La_pantalla_filtra_exporta_con_totales_y_valida_las_fechas()
    {
        var articulo = await ArticuloAsync("Manubrio libro IVA");
        var cliente = await ClienteAsync("Cliente pantalla IVA");
        await ConfirmarAsync(new NuevoComprobanteDto("Factura", cliente.Id, [new(articulo.Id, 1)], [Efectivo(2420)]));

        var api = new ClienteApi(Admin);
        var vm = new LibroIvaViewModel(api, api, api) { Codigo = cliente.Codigo };
        await vm.IniciarAsync();
        Assert.Null(vm.Error);
        Assert.Equal(1, vm.Renglones);
        Assert.NotEqual(0, vm.Depositos.Count - 1);
        var tabla = vm.Exportar()!;
        Assert.Equal(2, tabla.Filas.Count);
        Assert.Equal(("TOTAL", 2420m), (tabla.Filas[^1][4], tabla.Filas[^1][^1]));
        Assert.All(tabla.Filas, f => Assert.Equal(tabla.Titulos.Count, f.Length));

        vm.Letra = vm.Letras.Single(l => l.Valor == "A");
        await vm.BuscarAsync();
        Assert.True(vm.SinDatos);
        await vm.LimpiarAsync();
        Assert.True(vm.Renglones >= 1);

        vm.Desde = DateTime.Today.AddDays(1);
        await vm.BuscarAsync();
        Assert.Contains("posterior", vm.Error);
    }

    [Fact]
    public async Task El_que_solo_consulta_ventas_no_ve_el_libro_de_compras()
    {
        await EnviarAsync<object>("/usuarios", new Contratos.Configuracion.CrearUsuarioDto("sinlibros", "Sin libros", Domain.Seguridad.RolesPredefinidos.Consulta, "1234", null));
        var http = await Api.ComoAsync("sinlibros", "1234");
        await http.PostAsJsonAsync("/auth/cambiar-clave", new { claveActual = "1234", claveNueva = "4321" }, Ct);
        http = await Api.ComoAsync("sinlibros", "4321");
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/ventas/libro-iva", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.GetAsync("/compras/libro-iva", Ct)).StatusCode);
    }
}
