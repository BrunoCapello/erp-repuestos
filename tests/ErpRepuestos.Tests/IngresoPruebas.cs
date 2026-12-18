using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Domain.Auditoria;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Infrastructure.Persistencia;
using ErpRepuestos.Infrastructure.Seguridad;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ErpRepuestos.Tests;

public sealed class IngresoPruebas(BaseDeDatosDePrueba bd) : IClassFixture<BaseDeDatosDePrueba>, IAsyncLifetime
{
    private const string ClaveInicial = "Admin1234";

    private WebApplicationFactory<Program> fabrica = null!;
    private HttpClient http = null!;

    private CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync()
    {
        fabrica = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b
            .UseSetting("ConnectionStrings:Erp", bd.CadenaConexion)
            .UseSetting("Erp:ClaveAdministradorInicial", ClaveInicial));
        http = fabrica.CreateClient();
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync() => await fabrica.DisposeAsync();

    [Fact]
    public async Task Con_clave_inicial_entra_pero_no_puede_operar_hasta_cambiarla()
    {
        var usuario = await CrearUsuarioAsync("caja1", "Clave1234", debeCambiar: true);

        var token = await IngresarAsync(usuario, "Clave1234");
        var sesion = await ObtenerAsync<Sesion>("/auth/yo", token);
        Assert.True(sesion.DebeCambiarClave);
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync("/depositos", token)).StatusCode);

        var nuevoToken = await CambiarClaveAsync(token, "Clave1234", "ClaveNueva9");

        Assert.False((await ObtenerAsync<Sesion>("/auth/yo", nuevoToken)).DebeCambiarClave);
        Assert.Equal(HttpStatusCode.OK, (await GetAsync("/depositos", nuevoToken)).StatusCode);
        Assert.NotNull(await IngresarAsync(usuario, "ClaveNueva9"));
    }

    [Fact]
    public async Task Admin_inicial_existe_con_todos_los_permisos()
    {
        var token = await IngresarAsync("admin", ClaveInicial);

        var sesion = await ObtenerAsync<Sesion>("/auth/yo", token);

        Assert.Equal(["Administrador"], sesion.Roles);
        Assert.Equivalent(Permisos.Todos, sesion.Permisos);
        Assert.True(sesion.DebeCambiarClave);
    }

    [Fact]
    public async Task Clave_incorrecta_da_401_y_al_quinto_intento_bloquea()
    {
        var usuario = await CrearUsuarioAsync("vend1", "Clave1234", debeCambiar: false);

        for (var i = 1; i <= 4; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await PostIngresoAsync(usuario, "mal")).StatusCode);
        }

        Assert.Equal((HttpStatusCode)423, (await PostIngresoAsync(usuario, "mal")).StatusCode);
        // Bloqueado: ni con la clave correcta entra.
        Assert.Equal((HttpStatusCode)423, (await PostIngresoAsync(usuario, "Clave1234")).StatusCode);

        using var scope = fabrica.Services.CreateScope();
        var acciones = await scope.ServiceProvider.GetRequiredService<ErpDbContext>().Auditoria
            .Where(r => r.Usuario == usuario).Select(r => r.Accion).ToListAsync(Ct);
        Assert.Contains(AccionAuditoria.UsuarioBloqueado, acciones);
    }

    [Fact]
    public async Task Usuario_inexistente_o_inactivo_da_el_mismo_error()
    {
        var inactivo = await CrearUsuarioAsync("baja1", "Clave1234", debeCambiar: false, activo: false);

        var r1 = await PostIngresoAsync("no-existe", "Clave1234");
        var r2 = await PostIngresoAsync(inactivo, "Clave1234");

        Assert.Equal(HttpStatusCode.Unauthorized, r1.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, r2.StatusCode);
    }

    [Fact]
    public async Task El_cliente_de_escritorio_ingresa_y_cambia_la_clave_contra_la_api_real()
    {
        var usuario = await CrearUsuarioAsync("mostrador1", "Clave1234", debeCambiar: true);
        var api = new ClienteApi(fabrica.CreateClient());

        var fallido = await api.IngresarAsync(usuario, "mal");
        var ingreso = await api.IngresarAsync(usuario, "Clave1234");
        var cambio = await api.CambiarClaveAsync("Clave1234", "corta");
        var cambioOk = await api.CambiarClaveAsync("Clave1234", "ClaveNueva9");

        Assert.Equal("Usuario o clave incorrectos.", fallido.Error);
        Assert.True(ingreso.Valor!.DebeCambiarClave);
        Assert.Contains("al menos 8 caracteres", cambio.Error);
        Assert.False(cambioOk.Valor!.DebeCambiarClave);
        Assert.Equal(usuario, cambioOk.Valor.Usuario);
    }

    [Fact]
    public async Task Sin_token_no_hay_acceso()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync("/depositos", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync("/auth/yo", Ct)).StatusCode);
    }

    private async Task<string> CrearUsuarioAsync(string nombre, string clave, bool debeCambiar, bool activo = true)
    {
        _ = http; // asegura que la app arrancó y corrió las migraciones
        using var scope = fabrica.Services.CreateScope();
        var usuarios = scope.ServiceProvider.GetRequiredService<UserManager<Usuario>>();
        var usuario = new Usuario { UserName = nombre, NombreCompleto = nombre, DebeCambiarClave = debeCambiar, Activo = activo };
        Assert.True((await usuarios.CreateAsync(usuario, clave)).Succeeded);
        Assert.True((await usuarios.AddToRoleAsync(usuario, RolesPredefinidos.Vendedor)).Succeeded);
        return nombre;
    }

    private Task<HttpResponseMessage> PostIngresoAsync(string usuario, string clave) =>
        http.PostAsJsonAsync("/auth/ingresar", new { usuario, clave }, Ct);

    private async Task<string> IngresarAsync(string usuario, string clave)
    {
        var respuesta = await PostIngresoAsync(usuario, clave);
        respuesta.EnsureSuccessStatusCode();
        return (await respuesta.Content.ReadFromJsonAsync<Token>(Ct))!.AccessToken;
    }

    private async Task<string> CambiarClaveAsync(string token, string actual, string nueva)
    {
        using var pedido = new HttpRequestMessage(HttpMethod.Post, "/auth/cambiar-clave")
        {
            Content = JsonContent.Create(new { claveActual = actual, claveNueva = nueva }),
        };
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var respuesta = await http.SendAsync(pedido, Ct);
        respuesta.EnsureSuccessStatusCode();
        return (await respuesta.Content.ReadFromJsonAsync<Token>(Ct))!.AccessToken;
    }

    private Task<HttpResponseMessage> GetAsync(string url, string token)
    {
        var pedido = new HttpRequestMessage(HttpMethod.Get, url);
        pedido.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return http.SendAsync(pedido, Ct);
    }

    private async Task<T> ObtenerAsync<T>(string url, string token)
    {
        var respuesta = await GetAsync(url, token);
        respuesta.EnsureSuccessStatusCode();
        return (await respuesta.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    private sealed record Token(string AccessToken);

    private sealed record Sesion(string Usuario, bool DebeCambiarClave, List<string> Roles, List<string> Permisos);
}
