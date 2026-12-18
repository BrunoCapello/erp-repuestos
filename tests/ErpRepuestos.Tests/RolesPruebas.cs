using System.Net;
using System.Net.Http.Json;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Domain.Auditoria;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ErpRepuestos.Tests;

public sealed class RolesPruebas(BaseDeDatosDePrueba bd) : IClassFixture<BaseDeDatosDePrueba>, IAsyncLifetime
{
    private ApiDePrueba api = null!;
    private HttpClient admin = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        api = new ApiDePrueba(bd.CadenaConexion);
        admin = await api.ComoAdminAsync();
    }

    public async ValueTask DisposeAsync() => await api.DisposeAsync();

    [Fact]
    public async Task Lista_los_roles_predefinidos_y_el_catalogo_completo()
    {
        var roles = await admin.GetFromJsonAsync<List<RolDto>>("/roles", Ct);
        var catalogo = await admin.GetFromJsonAsync<List<PermisoDto>>("/roles/permisos", Ct);

        var administrador = roles!.Single(r => r.Nombre == RolesPredefinidos.Administrador);
        Assert.True(administrador.Protegido);
        Assert.Equal(Permisos.Todos, administrador.Permisos);
        Assert.True(administrador.CantidadUsuarios >= 1);
        Assert.Equal(Permisos.Todos, catalogo!.Select(p => p.Codigo));
        Assert.All(catalogo!, p => Assert.False(string.IsNullOrWhiteSpace(p.Descripcion)));
    }

    [Fact]
    public async Task Crear_y_editar_un_rol_queda_auditado_y_aplica_al_ingresar()
    {
        var creado = await CrearAsync("Cajero", Permisos.VentasConsultar, Permisos.BancosGestionar);
        Assert.Equal([Permisos.VentasConsultar, Permisos.BancosGestionar], creado.Permisos);

        var editado = await admin.PutAsJsonAsync($"/roles/{creado.Id}",
            new GuardarRolDto("Caja", [Permisos.BancosGestionar, Permisos.ClientesVer]), Ct);
        Assert.Equal(HttpStatusCode.OK, editado.StatusCode);
        var rol = await editado.Content.ReadFromJsonAsync<RolDto>(Ct);
        Assert.Equal("Caja", rol!.Nombre);
        Assert.Equal([Permisos.ClientesVer, Permisos.BancosGestionar], rol.Permisos);

        var auditoria = await AuditoriaDeAsync(creado.Id);
        Assert.Equal([AccionAuditoria.Alta, AccionAuditoria.Modificacion], auditoria.Select(r => r.Accion));
        Assert.Contains("ventas.consultar", auditoria[1].Cambios);

        // Un usuario con ese rol recibe esos permisos al ingresar.
        await admin.PostAsJsonAsync("/usuarios", new CrearUsuarioDto("cajera", "Cajera", "Caja", "1234", null), Ct);
        var http = await api.ComoAsync("cajera", "1234");
        await http.PostAsJsonAsync("/auth/cambiar-clave", new { claveActual = "1234", claveNueva = "4321" }, Ct);
        http = await api.ComoAsync("cajera", "4321");
        var sesion = await http.GetFromJsonAsync<SesionMinima>("/auth/yo", Ct);
        Assert.Equivalent(new[] { Permisos.ClientesVer, Permisos.BancosGestionar }, sesion!.Permisos);
    }

    [Fact]
    public async Task El_administrador_no_se_modifica_ni_se_borra()
    {
        var administrador = (await admin.GetFromJsonAsync<List<RolDto>>("/roles", Ct))!
            .Single(r => r.Protegido);

        var editar = await admin.PutAsJsonAsync($"/roles/{administrador.Id}",
            new GuardarRolDto("Jefe", [Permisos.VentasConsultar]), Ct);
        var borrar = await admin.DeleteAsync($"/roles/{administrador.Id}", Ct);

        Assert.Equal(HttpStatusCode.BadRequest, editar.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, borrar.StatusCode);
    }

    [Fact]
    public async Task Un_rol_con_usuarios_no_se_borra_y_uno_vacio_si()
    {
        var conUsuarios = await CrearAsync("Depósito", Permisos.ArticulosVer);
        await admin.PostAsJsonAsync("/usuarios", new CrearUsuarioDto("deposito", "Depósito", "Depósito", "1234", null), Ct);
        var vacio = await CrearAsync("Temporal", Permisos.ArticulosVer);

        var noSe = await admin.DeleteAsync($"/roles/{conUsuarios.Id}", Ct);
        var si = await admin.DeleteAsync($"/roles/{vacio.Id}", Ct);

        Assert.Equal(HttpStatusCode.BadRequest, noSe.StatusCode);
        Assert.Contains("usuario(s) asignado(s)", await noSe.Content.ReadAsStringAsync(Ct));
        Assert.Equal(HttpStatusCode.NoContent, si.StatusCode);
        Assert.Contains(AccionAuditoria.Baja, (await AuditoriaDeAsync(vacio.Id)).Select(r => r.Accion));
    }

    [Theory]
    [InlineData("", "nombre")]
    [InlineData("Vendedor", "nombre")]
    [InlineData("Sin permisos", "permisos")]
    [InlineData("Inventado", "permisos")]
    public async Task Valida_nombre_repetido_y_permisos(string nombre, string campo)
    {
        string[] permisos = nombre switch
        {
            "Sin permisos" => [],
            "Inventado" => ["borrar.todo"],
            _ => [Permisos.ArticulosVer],
        };

        var respuesta = await admin.PostAsJsonAsync("/roles", new GuardarRolDto(nombre, permisos), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        Assert.Contains($"\"{campo}\"", await respuesta.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task Sin_permiso_de_roles_no_se_accede()
    {
        await admin.PostAsJsonAsync("/usuarios", new CrearUsuarioDto("vend", "Vendedor", RolesPredefinidos.Vendedor, "1234", null), Ct);
        var http = await api.ComoAsync("vend", "1234");
        await http.PostAsJsonAsync("/auth/cambiar-clave", new { claveActual = "1234", claveNueva = "4321" }, Ct);
        http = await api.ComoAsync("vend", "4321");

        var respuesta = await http.GetAsync("/roles", Ct);

        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
    }

    private async Task<RolDto> CrearAsync(string nombre, params string[] permisos)
    {
        var respuesta = await admin.PostAsJsonAsync("/roles", new GuardarRolDto(nombre, permisos), Ct);
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        return (await respuesta.Content.ReadFromJsonAsync<RolDto>(Ct))!;
    }

    private async Task<List<RegistroAuditoria>> AuditoriaDeAsync(Guid id)
    {
        using var scope = api.Fabrica.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ErpDbContext>().Auditoria
            .Where(r => r.EntidadId == id.ToString())
            .OrderBy(r => r.Id)
            .ToListAsync(Ct);
    }

    private sealed record SesionMinima(List<string> Permisos);
}
