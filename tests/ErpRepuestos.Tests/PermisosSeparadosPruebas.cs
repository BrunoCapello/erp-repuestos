using System.Net;
using System.Net.Http.Json;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;
using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Contratos.Compras;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Contratos.Inventario;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ErpRepuestos.Tests;

/// <summary>Cada parte de artículos, compras y bancos tiene su permiso.</summary>
public sealed class PermisosSeparadosPruebas(BaseDeDatosDePrueba bd) : PruebasConApi(bd)
{
    private async Task<HttpClient> ConPermisosAsync(string usuario, params string[] permisos)
    {
        await EnviarAsync<RolDto>("/roles", new GuardarRolDto("Rol " + usuario, permisos));
        await EnviarAsync<object>("/usuarios", new CrearUsuarioDto(usuario, usuario, "Rol " + usuario, "1234", null));
        var http = await Api.ComoAsync(usuario, "1234");
        await http.PostAsJsonAsync("/auth/cambiar-clave", new { claveActual = "1234", claveNueva = "4321" }, Ct);
        return await Api.ComoAsync(usuario, "4321");
    }

    [Fact]
    public async Task Con_permiso_de_ubicacion_no_se_tocan_los_precios_ni_los_datos()
    {
        var a = await ArticuloAsync("Manillar de prueba");
        var http = await ConPermisosAsync("deposito", Permisos.ArticulosVer, Permisos.ArticulosUbicacion);

        // Aunque el pedido traiga otro costo y otra descripción, el servidor cambia solo la ubicación.
        var guardado = await EnviarAsync<ArticuloDto>($"/articulos/{a.Id}", new GuardarArticuloDto(a.Codigo, "Otra cosa", null, null, null, "Pesos", 1, 5, null, "Exento",
            "999", null, null, 9, null, Ubicacion: "10D"), http, put: true);
        Assert.Equal(("10D", "Manillar de prueba", (decimal?)null, "General"), (guardado.Ubicacion, guardado.Descripcion, guardado.Costo, guardado.AlicuotaIva));
        Assert.Equal(1000m, (await LeerAsync<ArticuloDto>($"/articulos/{a.Id}")).Costo);

        Assert.Equal(HttpStatusCode.Forbidden, (await http.PostAsJsonAsync("/articulos", new { descripcion = "x" }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.PostAsync($"/articulos/{a.Id}/baja", null, Ct)).StatusCode);

        var vm = new ArticulosViewModel(new ClienteApi(http), puedeDatos: false, puedeUbicacion: true, puedePrecios: false, veCostos: false);
        await vm.IniciarAsync();
        for (var i = 0; vm.Ficha is null && i < 200; i++)
        {
            await Task.Delay(25, Ct); // la ficha del elegido llega después que la lista
        }

        Assert.Equal((true, false, false), (vm.HabilitaUbicacion, vm.HabilitaDatos, vm.HabilitaPrecios));
        Assert.Equal((false, false), (vm.NuevoCommand.CanExecute(null), vm.VeEliminar));
        Assert.Equal("Tu rol permite cambiar solo la ubicación.", vm.TextoPermisos);
        vm.Ubicacion = "11A";
        await vm.GuardarCommand.ExecuteAsync(null);
        Assert.Null(vm.Error);
        Assert.Equal("11A", vm.Ficha!.Ubicacion);
        Assert.Equal(1000m, (await LeerAsync<ArticuloDto>($"/articulos/{a.Id}")).Costo);
    }

    [Fact]
    public async Task Sin_permiso_de_costos_se_ven_los_precios_de_venta_y_ningun_costo()
    {
        await EnviarAsync<List<TramoPrecioDto>>("/tramos-precio", new GuardarTramosDto([new(null, 0, 50, 30, 40)]), put: true);
        var a = await ArticuloAsync("Pedal de prueba");
        var proveedor = await EnviarAsync<ProveedorDto>("/proveedores", new GuardarProveedorDto(null, "Proveedor de prueba", null, null, "ConsumidorFinal"));
        await EnviarAsync<ArticuloDto>($"/articulos/{a.Id}", new GuardarArticuloDto(a.Codigo, a.Descripcion, null, null, null, "Pesos", 1000, null, null, "General",
            null, null, null, 0, null, Proveedores: [new(proveedor.Id, "P-1", 990)]), put: true);
        await EnviarAsync<StockArticuloDetalleDto>("/stock/ajustes", new NuevoAjusteStockDto(a.Id, (await LeerAsync<List<DepositoDto>>("/depositos"))[0].Id, "Ingreso", 3, "AjusteManual"));

        var http = await ConPermisosAsync("mostrador", Permisos.ArticulosVer, Permisos.ArticulosEditar, Permisos.StockAjustar);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.GetAsync("/tramos-precio", Ct)).StatusCode);

        // Se mira el texto que viaja: ni el costo ni lo que se pagó, en ninguna consulta de artículos o de stock.
        foreach (var ruta in new[] { "/articulos?texto=pedal", "/articulos/elegir?texto=pedal", $"/articulos/{a.Id}", $"/articulos/codigo/{a.Codigo}", "/stock?texto=pedal", $"/stock/articulo/{a.Id}/movimientos" })
        {
            var texto = await http.GetStringAsync(ruta, Ct);
            Assert.DoesNotMatch(@":(1000|990)(\.0+)?[,}\]]", texto); // como valor: suelto, puede aparecer en una fecha o en un id
            Assert.Matches("\"costo(Unitario)?\":null", texto);
            Assert.DoesNotMatch("\"margen[A-Z][a-z]+\":[0-9]", texto);
        }

        var api = new ClienteApi(http);
        var vm = new ArticulosViewModel(api, puedeDatos: true, puedeUbicacion: false, puedePrecios: false, veCostos: false);
        vm.FiltroTexto.Texto = "pedal"; // la base la comparten las otras pruebas
        await vm.IniciarAsync();
        for (var i = 0; vm.Ficha is null && i < 200; i++)
        {
            await Task.Delay(25, Ct);
        }

        Assert.Equal((1500m, 1815m, 1300m), (vm.PublicoNeto, vm.PublicoFinal, vm.MayoristaNeto));

        // Guardar los datos sin ver los costos no los borra, tampoco el precio del proveedor.
        vm.Descripcion = "Pedal cambiado";
        await vm.GuardarCommand.ExecuteAsync(null);
        Assert.Null(vm.Error);
        var guardado = await LeerAsync<ArticuloDto>($"/articulos/{a.Id}");
        Assert.Equal(("Pedal cambiado", 1000m, 990m), (guardado.Descripcion, guardado.Costo, guardado.Proveedores!.Single().Precio));

        var stock = new ConsultaStockViewModel(api, api, veCostos: false);
        stock.FiltroTexto.Texto = "pedal";
        await stock.IniciarAsync();
        Assert.Equal((3m, "", false), (stock.Filas.Single().Dato.Stock, stock.TextoTotal, stock.Filas[0].SinCosto));
        var exportado = ((IExportable)stock).Exportar()!;
        Assert.Equal((9, 9), (exportado.Titulos.Count, exportado.Filas[0].Length)); // con Mínimo y Faltan
        Assert.DoesNotContain(exportado.Titulos, t => t.Contains("osto") || t.Contains("alorizado"));

        var listas = new ListasPreciosViewModel(api, puedeEditar: false, veCostos: false) { Busqueda = "pedal" };
        await listas.IniciarAsync();
        Assert.Null(listas.Error);
        Assert.Equal(1815m, listas.Articulos.Single().Precios.PublicoFinal);
    }

    [Fact]
    public async Task Con_permiso_de_precios_cambia_el_costo_y_no_la_ubicacion()
    {
        var a = await ArticuloAsync("Espejo de prueba");
        var http = await ConPermisosAsync("precios", Permisos.ArticulosVer, Permisos.ArticulosPrecios);
        var guardado = await EnviarAsync<ArticuloDto>($"/articulos/{a.Id}", new GuardarArticuloDto(a.Codigo, "Otra cosa", null, null, null, "Pesos", 1500, 100, null, "General",
            null, null, null, 0, null, Ubicacion: "10D"), http, put: true);
        Assert.Equal((1500m, "Espejo de prueba", (string?)null), (guardado.Costo, guardado.Descripcion, guardado.Ubicacion));
    }

    [Theory]
    [InlineData(Permisos.ProveedoresVer, "/proveedores", "/compras/deudas")]
    [InlineData(Permisos.ComprasPagos, "/compras/deudas", "/compras/libro-iva?desde=2026-01-01&hasta=2026-01-31")]
    [InlineData(Permisos.ChequesTerceros, "/cheques", "/cheques-propios")]
    [InlineData(Permisos.ChequesPropios, "/cheques-propios", "/fondos/movimientos")]
    [InlineData(Permisos.CajaDiaria, "/fondos/movimientos", "/cheques")]
    [InlineData(Permisos.BancosCuentas, "/chequeras", "/proveedores")]
    public async Task Cada_permiso_abre_lo_suyo_y_nada_mas(string permiso, string permitida, string negada)
    {
        var http = await ConPermisosAsync(permiso.Replace('.', '-'), permiso);
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync(permitida, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.GetAsync(negada, Ct)).StatusCode);
    }

    [Fact]
    public async Task Las_tablas_auxiliares_numeran_solas_y_no_repiten()
    {
        var bancos = await LeerAsync<List<ItemTablaDto>>("/tablas/Banco");
        // El número de un banco es el del cheque, no uno automático: Mercado Pago no tiene.
        Assert.Equal("Mercado Pago", Assert.Single(bancos, b => b.Codigo is null).Nombre);
        Assert.Equal(bancos.Count, bancos.Select(b => b.Codigo).Distinct().Count());

        var zona = await EnviarAsync<ItemTablaDto>("/tablas/Zona", new GuardarItemTablaDto(null, "Centro"));
        Assert.Equal("1", zona.Codigo);
        await EnviarAsync<ItemTablaDto>("/tablas/Zona", new GuardarItemTablaDto("40", "Oeste"));
        Assert.Equal("41", (await EnviarAsync<ItemTablaDto>("/tablas/Zona", new GuardarItemTablaDto("", "Este"))).Codigo);
        await RechazaAsync("/tablas/Zona", new GuardarItemTablaDto("40", "Otra"), "ya es de");

        // Borrar el código al editar no lo pierde.
        var editada = await EnviarAsync<ItemTablaDto>($"/tablas/Zona/{zona.Id}", new GuardarItemTablaDto(null, "Centro norte"), put: true);
        Assert.Equal(("1", "Centro norte"), (editada.Codigo, editada.Nombre));
    }
}

/// <summary>Lo que hace la migración con una base que ya tenía roles y tablas cargadas.</summary>
public sealed class MigracionPermisosPruebas(BaseDeDatosDePrueba bd) : IClassFixture<BaseDeDatosDePrueba>
{
    [Fact]
    public async Task Los_roles_conservan_lo_que_podian_y_los_codigos_vacios_se_completan()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var contexto = new ErpDbContext(new DbContextOptionsBuilder<ErpDbContext>().UseNpgsql(bd.CadenaConexion).UseSnakeCaseNamingConvention().Options);
        var migrador = contexto.GetService<IMigrator>();
        await migrador.MigrateAsync("FichaCliente", ct);
        await using var conexion = new NpgsqlConnection(bd.CadenaConexion);
        await conexion.OpenAsync(ct);
        await EjecutarAsync("""
            INSERT INTO roles (id, name, normalized_name) VALUES ('00000000-0000-0000-0000-000000000001', 'Compras', 'COMPRAS');
            INSERT INTO roles_permisos (role_id, claim_type, claim_value) VALUES
                ('00000000-0000-0000-0000-000000000001', 'permiso', 'compras.gestionar'),
                ('00000000-0000-0000-0000-000000000001', 'permiso', 'articulos.editar'),
                ('00000000-0000-0000-0000-000000000001', 'permiso', 'articulos.ver');
            """);
        foreach (var (nombre, codigo) in new[] { ("Beta", "NULL"), ("Alfa", "NULL"), ("Gama", "'7'"), ("Delta", "'4.1.01'") })
        {
            await EjecutarAsync($"INSERT INTO tablas_auxiliares (id, tipo, nombre, codigo, por_defecto, activo, creado_en) VALUES (gen_random_uuid(), 'Zona', '{nombre}', {codigo}, false, true, now())");
        }

        await migrador.MigrateAsync(cancellationToken: ct);

        Assert.Equal(
            ["articulos.clasificaciones", "articulos.costos", "articulos.editar", "articulos.etiquetas", "articulos.precios", "articulos.ubicacion", "articulos.ver", "compras.comprobantes", "compras.libro-iva",
                "compras.ordenes", "compras.pagos", "proveedores.editar", "proveedores.ver"],
            await LeerAsync("SELECT claim_value FROM roles_permisos ORDER BY claim_value COLLATE \"C\""));
        Assert.Equal(["Alfa=8", "Beta=9", "Delta=4.1.01", "Gama=7"], await LeerAsync("SELECT nombre || '=' || codigo FROM tablas_auxiliares ORDER BY nombre"));

        await migrador.MigrateAsync("FichaCliente", ct);
        Assert.Equal(["articulos.editar", "articulos.ver", "compras.gestionar"], await LeerAsync("SELECT claim_value FROM roles_permisos ORDER BY claim_value COLLATE \"C\""));

        async Task EjecutarAsync(string sql)
        {
            await using var comando = new NpgsqlCommand(sql, conexion);
            await comando.ExecuteNonQueryAsync(ct);
        }

        async Task<List<string>> LeerAsync(string sql)
        {
            await using var comando = new NpgsqlCommand(sql, conexion);
            await using var lector = await comando.ExecuteReaderAsync(ct);
            var lista = new List<string>();
            while (await lector.ReadAsync(ct))
            {
                lista.Add(lector.GetString(0));
            }

            return lista;
        }
    }
}
