using System.Net;
using System.Net.Http.Json;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Domain.Auditoria;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ErpRepuestos.Tests;

public sealed class UsuariosPruebas(BaseDeDatosDePrueba bd) : IClassFixture<BaseDeDatosDePrueba>, IAsyncLifetime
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
    public async Task Alta_de_usuario_queda_con_cambio_de_clave_pendiente_y_auditada()
    {
        var creado = await CrearAsync("Juan", RolesPredefinidos.Vendedor, tope: 10);

        Assert.Equal("juan", creado.Usuario);
        Assert.True(creado.DebeCambiarClave);
        Assert.Equal(10, creado.TopeDescuento);

        var http = await api.ComoAsync("juan", "Clave1234");
        var sesion = await http.GetFromJsonAsync<SesionMinima>("/auth/yo", Ct);
        Assert.True(sesion!.DebeCambiarClave);

        var alta = (await AuditoriaDeAsync(creado.Id)).Single(r => r.Accion == AccionAuditoria.Alta);
        Assert.Equal("admin", alta.Usuario);
    }

    [Fact]
    public async Task Datos_invalidos_devuelven_errores_por_campo()
    {
        var r1 = await admin.PostAsJsonAsync("/usuarios", new CrearUsuarioDto("x", "X", RolesPredefinidos.Vendedor, "Clave1234", null), Ct);
        var r2 = await admin.PostAsJsonAsync("/usuarios", new CrearUsuarioDto("pedro", "Pedro", "NoExiste", "Clave1234", null), Ct);
        var r3 = await admin.PostAsJsonAsync("/usuarios", new CrearUsuarioDto("pedro", "Pedro", RolesPredefinidos.Vendedor, "123", null), Ct);
        var r4 = await admin.PostAsJsonAsync("/usuarios", new CrearUsuarioDto("pedro", "Pedro", RolesPredefinidos.Vendedor, "Clave1234", 150), Ct);

        Assert.All([r1, r2, r3, r4], r => Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode));
        Assert.Contains("entre 3 y 50", await r1.Content.ReadAsStringAsync(Ct));
        Assert.Contains("no existe", await r2.Content.ReadAsStringAsync(Ct));
        Assert.Contains("4 caracteres", await r3.Content.ReadAsStringAsync(Ct));
        Assert.Contains("entre 0 y 100", await r4.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task La_comision_arranca_vacia_y_se_puede_cargar()
    {
        var creado = await CrearAsync("Comisionista", RolesPredefinidos.Vendedor, tope: null);
        Assert.Null(creado.Comision);

        var editado = await admin.PutAsJsonAsync($"/usuarios/{creado.Id}",
            new EditarUsuarioDto(creado.NombreCompleto, RolesPredefinidos.Vendedor, null, 2.5m), Ct);
        Assert.Equal(2.5m, (await editado.Content.ReadFromJsonAsync<UsuarioDto>(Ct))!.Comision);

        var invalido = await admin.PutAsJsonAsync($"/usuarios/{creado.Id}",
            new EditarUsuarioDto(creado.NombreCompleto, RolesPredefinidos.Vendedor, null, 101), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, invalido.StatusCode);
    }

    [Fact]
    public async Task Usuario_duplicado_no_se_crea()
    {
        await CrearAsync("Maria", RolesPredefinidos.Vendedor);

        var repetido = await admin.PostAsJsonAsync("/usuarios", new CrearUsuarioDto("MARIA", "Otra", RolesPredefinidos.Vendedor, "Clave1234", null), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, repetido.StatusCode);
        Assert.Contains("Ya existe", await repetido.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task Editar_cambia_rol_y_audita_antes_y_despues()
    {
        var creado = await CrearAsync("Lucas", RolesPredefinidos.Vendedor);

        var respuesta = await admin.PutAsJsonAsync($"/usuarios/{creado.Id}", new EditarUsuarioDto("Lucas Pérez", RolesPredefinidos.Consulta, null), Ct);
        var editado = await respuesta.Content.ReadFromJsonAsync<UsuarioDto>(Ct);

        Assert.Equal(RolesPredefinidos.Consulta, editado!.Rol);
        var modificacion = (await AuditoriaDeAsync(creado.Id)).Single(r => r.Accion == AccionAuditoria.Modificacion);
        Assert.Contains("Lucas Pérez", modificacion.Cambios);
        Assert.Contains(RolesPredefinidos.Consulta, modificacion.Cambios);
    }

    [Fact]
    public async Task Baja_impide_ingresar_y_reactivar_lo_habilita()
    {
        var creado = await CrearAsync("Sofia", RolesPredefinidos.Vendedor);

        (await admin.PostAsync($"/usuarios/{creado.Id}/baja", null, Ct)).EnsureSuccessStatusCode();
        var ingresoDadoDeBaja = await api.Fabrica.CreateClient().PostAsJsonAsync("/auth/ingresar", new { usuario = "sofia", clave = "Clave1234" }, Ct);
        (await admin.PostAsync($"/usuarios/{creado.Id}/reactivar", null, Ct)).EnsureSuccessStatusCode();
        var ingresoReactivado = await api.Fabrica.CreateClient().PostAsJsonAsync("/auth/ingresar", new { usuario = "sofia", clave = "Clave1234" }, Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, ingresoDadoDeBaja.StatusCode);
        Assert.Equal(HttpStatusCode.OK, ingresoReactivado.StatusCode);
    }

    [Fact]
    public async Task No_se_puede_dejar_el_sistema_sin_administrador()
    {
        var usuariosHttp = await admin.GetFromJsonAsync<List<UsuarioDto>>("/usuarios", Ct);
        var adminDto = usuariosHttp!.Single(u => u.Usuario == "admin");

        var bajaPropia = await admin.PostAsync($"/usuarios/{adminDto.Id}/baja", null, Ct);
        var cambioRol = await admin.PutAsJsonAsync($"/usuarios/{adminDto.Id}", new EditarUsuarioDto("Admin", RolesPredefinidos.Vendedor, null), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, bajaPropia.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, cambioRol.StatusCode);
        Assert.Contains("único administrador", await cambioRol.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task Resetear_clave_desbloquea_y_obliga_a_cambiarla()
    {
        var creado = await CrearAsync("Tomas", RolesPredefinidos.Vendedor);
        var anonimo = api.Fabrica.CreateClient();
        for (var i = 0; i < 5; i++)
        {
            await anonimo.PostAsJsonAsync("/auth/ingresar", new { usuario = "tomas", clave = "mal" }, Ct);
        }

        var lista = await admin.GetFromJsonAsync<List<UsuarioDto>>("/usuarios", Ct);
        Assert.True(lista!.Single(u => u.Id == creado.Id).Bloqueado);

        var reseteo = await admin.PostAsJsonAsync($"/usuarios/{creado.Id}/resetear-clave", new ResetearClaveDto("Temporal99"), Ct);
        var dto = await reseteo.Content.ReadFromJsonAsync<UsuarioDto>(Ct);

        Assert.False(dto!.Bloqueado);
        Assert.True(dto.DebeCambiarClave);
        var ingreso = await anonimo.PostAsJsonAsync("/auth/ingresar", new { usuario = "tomas", clave = "Temporal99" }, Ct);
        Assert.Equal(HttpStatusCode.OK, ingreso.StatusCode);
        Assert.Contains(AccionAuditoria.ReseteoDeClave, (await AuditoriaDeAsync(creado.Id)).Select(r => r.Accion));
    }

    [Fact]
    public async Task Desbloquear_permite_volver_a_entrar_con_la_misma_clave()
    {
        var creado = await CrearAsync("Valen", RolesPredefinidos.Vendedor);
        var anonimo = api.Fabrica.CreateClient();
        for (var i = 0; i < 5; i++)
        {
            await anonimo.PostAsJsonAsync("/auth/ingresar", new { usuario = "valen", clave = "mal" }, Ct);
        }

        (await admin.PostAsync($"/usuarios/{creado.Id}/desbloquear", null, Ct)).EnsureSuccessStatusCode();

        var ingreso = await anonimo.PostAsJsonAsync("/auth/ingresar", new { usuario = "valen", clave = "Clave1234" }, Ct);
        Assert.Equal(HttpStatusCode.OK, ingreso.StatusCode);
    }

    [Fact]
    public async Task Un_vendedor_no_puede_administrar_usuarios()
    {
        var creado = await CrearAsync("Vend", RolesPredefinidos.Vendedor);
        var vendedor = await api.ComoAsync("vend", "Clave1234");
        await vendedor.PostAsJsonAsync("/auth/cambiar-clave", new { claveActual = "Clave1234", claveNueva = "Vendedor99" }, Ct);
        vendedor = await api.ComoAsync("vend", "Vendedor99");

        var respuesta = await vendedor.GetAsync("/usuarios", Ct);

        Assert.Equal(HttpStatusCode.Forbidden, respuesta.StatusCode);
        Assert.NotEqual(Guid.Empty, creado.Id);
    }

    private async Task<UsuarioDto> CrearAsync(string usuario, string rol, decimal? tope = null)
    {
        var respuesta = await admin.PostAsJsonAsync("/usuarios", new CrearUsuarioDto(usuario, usuario, rol, "Clave1234", tope), Ct);
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        return (await respuesta.Content.ReadFromJsonAsync<UsuarioDto>(Ct))!;
    }

    private async Task<List<RegistroAuditoria>> AuditoriaDeAsync(Guid id)
    {
        using var scope = api.Fabrica.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ErpDbContext>().Auditoria
            .Where(r => r.EntidadId == id.ToString())
            .OrderBy(r => r.Id)
            .ToListAsync(Ct);
    }

    private sealed record SesionMinima(bool DebeCambiarClave);
}
