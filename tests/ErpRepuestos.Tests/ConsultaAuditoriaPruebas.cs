using System.Net;
using System.Net.Http.Json;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Infrastructure.Auditoria;

namespace ErpRepuestos.Tests;

public sealed class ConsultaAuditoriaPruebas(BaseDeDatosDePrueba bd) : IClassFixture<BaseDeDatosDePrueba>, IAsyncLifetime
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
    public async Task Muestra_lo_mas_nuevo_primero_con_textos_legibles()
    {
        await admin.PostAsJsonAsync("/usuarios", new CrearUsuarioDto("lucia", "Lucía", RolesPredefinidos.Vendedor, "1234", 5), Ct);

        var pagina = await ConsultarAsync("?entidad=Usuario&accion=Alta");

        var alta = pagina.Items.First(r => r.Registro == "lucia");
        Assert.Equal("Alta", alta.AccionTexto);
        Assert.Equal("Usuario", alta.EntidadTexto);
        Assert.Equal("admin", alta.Usuario);
        Assert.Contains(alta.Cambios, c => c.Campo == "Nombre completo" && c.Despues == "Lucía");
        Assert.Contains(alta.Cambios, c => c.Campo == "Tope descuento" && c.Despues == "5");
        Assert.True(pagina.Items.Zip(pagina.Items.Skip(1)).All(p => p.First.Fecha >= p.Second.Fecha));
    }

    [Fact]
    public async Task Filtra_por_usuario_accion_y_fechas()
    {
        var antes = DateTimeOffset.UtcNow.AddSeconds(-1);
        var fallido = await api.Fabrica.CreateClient().PostAsJsonAsync("/auth/ingresar", new { usuario = "admin", clave = "mal" }, Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, fallido.StatusCode);

        var pagina = await ConsultarAsync($"?accion=IngresoFallido&desde={Uri.EscapeDataString(antes.ToString("O"))}");
        var futuro = await ConsultarAsync($"?desde={Uri.EscapeDataString(DateTimeOffset.UtcNow.AddDays(1).ToString("O"))}");

        Assert.Single(pagina.Items);
        Assert.Equal("Ingreso fallido", pagina.Items[0].AccionTexto);
        Assert.Empty(futuro.Items);
    }

    [Fact]
    public async Task Un_rol_borrado_conserva_su_nombre_y_muestra_permisos_agregados()
    {
        var creado = await (await admin.PostAsJsonAsync("/roles", new GuardarRolDto("Efímero", [Permisos.ArticulosVer]), Ct))
            .Content.ReadFromJsonAsync<RolDto>(Ct);
        await admin.PutAsJsonAsync($"/roles/{creado!.Id}", new GuardarRolDto("Efímero", [Permisos.ArticulosVer, Permisos.StockAjustar]), Ct);
        await admin.DeleteAsync($"/roles/{creado.Id}", Ct);

        var pagina = await ConsultarAsync("?entidad=Rol");
        var delRol = pagina.Items.Where(r => r.EntidadId == creado.Id.ToString()).ToList();

        Assert.Equal(["Baja", "Modificación", "Alta"], delRol.Select(r => r.AccionTexto));
        Assert.All(delRol.Where(r => r.AccionTexto != "Modificación"), r => Assert.Equal("Efímero", r.Registro));
        Assert.Contains(delRol[1].Cambios, c => c.Campo == "Permisos (agregados)" && c.Despues == Permisos.StockAjustar);
    }

    [Fact]
    public async Task Pagina_y_limita_el_tamano()
    {
        var primera = await ConsultarAsync("?tamano=2&pagina=1");
        var enorme = await ConsultarAsync("?tamano=100000");

        Assert.Equal(2, primera.Items.Count);
        Assert.True(primera.Total > 2);
        Assert.Equal(ServicioConsultaAuditoria.TamanoMaximo, enorme.TamanoPagina);
    }

    [Fact]
    public async Task Los_filtros_traen_usuarios_y_entidades_registradas()
    {
        var filtros = await admin.GetFromJsonAsync<FiltrosAuditoriaDto>("/auditoria/filtros", Ct);

        Assert.Contains("admin", filtros!.Usuarios);
        Assert.Contains(filtros.Entidades, e => e.Valor == "Usuario");
        Assert.Contains(filtros.Acciones, a => a.Valor == "Baja" && a.Texto == "Baja");
    }

    [Fact]
    public async Task Sin_permiso_de_auditoria_no_se_accede()
    {
        await admin.PostAsJsonAsync("/usuarios", new CrearUsuarioDto("vende", "Vende", RolesPredefinidos.Vendedor, "1234", null), Ct);
        var http = await api.ComoAsync("vende", "1234");
        await http.PostAsJsonAsync("/auth/cambiar-clave", new { claveActual = "1234", claveNueva = "4321" }, Ct);
        http = await api.ComoAsync("vende", "4321");

        Assert.Equal(HttpStatusCode.Forbidden, (await http.GetAsync("/auditoria", Ct)).StatusCode);
    }

    [Theory]
    [InlineData(null, 0)]
    [InlineData("no es json", 1)]
    [InlineData("{\"Activo\":{\"antes\":true,\"despues\":false}}", 1)]
    public void Lee_cambios_de_cualquier_forma(string? json, int filas)
    {
        var cambios = ServicioConsultaAuditoria.LeerCambios(json);

        Assert.Equal(filas, cambios.Count);
        if (json?.Contains("Activo") == true)
        {
            Assert.Equal(new CambioDto("Activo", "Sí", "No"), cambios[0]);
        }
    }

    private async Task<PaginaDto<RegistroAuditoriaDto>> ConsultarAsync(string filtros) =>
        (await admin.GetFromJsonAsync<PaginaDto<RegistroAuditoriaDto>>("/auditoria" + filtros, Ct))!;
}
