using System.Net;
using System.Net.Http.Json;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;
using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Contratos.Configuracion;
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
        Assert.Equal(("10D", "Manillar de prueba", 1000m, "General"), (guardado.Ubicacion, guardado.Descripcion, guardado.Costo, guardado.AlicuotaIva));

        Assert.Equal(HttpStatusCode.Forbidden, (await http.PostAsJsonAsync("/articulos", new { descripcion = "x" }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.PostAsync($"/articulos/{a.Id}/baja", null, Ct)).StatusCode);

        var vm = new ArticulosViewModel(new ClienteApi(http), puedeDatos: false, puedeUbicacion: true, puedePrecios: false);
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
        Assert.Equal(("11A", 1000m), (vm.Ficha!.Ubicacion, vm.Ficha.Costo));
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
        Assert.All(bancos, b => Assert.False(string.IsNullOrEmpty(b.Codigo)));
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
                ('00000000-0000-0000-0000-000000000001', 'permiso', 'articulos.editar');
            """);
        foreach (var (nombre, codigo) in new[] { ("Beta", "NULL"), ("Alfa", "NULL"), ("Gama", "'7'"), ("Delta", "'4.1.01'") })
        {
            await EjecutarAsync($"INSERT INTO tablas_auxiliares (id, tipo, nombre, codigo, por_defecto, activo, creado_en) VALUES (gen_random_uuid(), 'Zona', '{nombre}', {codigo}, false, true, now())");
        }

        await migrador.MigrateAsync(cancellationToken: ct);

        Assert.Equal(
            ["articulos.clasificaciones", "articulos.editar", "articulos.etiquetas", "articulos.precios", "articulos.ubicacion", "compras.comprobantes", "compras.libro-iva",
                "compras.ordenes", "compras.pagos", "proveedores.editar", "proveedores.ver"],
            await LeerAsync("SELECT claim_value FROM roles_permisos ORDER BY claim_value COLLATE \"C\""));
        Assert.Equal(["Alfa=8", "Beta=9", "Delta=4.1.01", "Gama=7"], await LeerAsync("SELECT nombre || '=' || codigo FROM tablas_auxiliares ORDER BY nombre"));

        await migrador.MigrateAsync("FichaCliente", ct);
        Assert.Equal(["articulos.editar", "compras.gestionar"], await LeerAsync("SELECT claim_value FROM roles_permisos ORDER BY claim_value COLLATE \"C\""));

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
