using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ErpRepuestos.Tests;

/// <summary>Levanta la API contra una base de prueba y da clientes HTTP ya logueados.</summary>
public sealed class ApiDePrueba(string cadenaConexion, Action<IWebHostBuilder>? configurar = null) : IAsyncDisposable
{
    public const string ClaveInicialAdmin = "Admin1234";
    public const string ClaveAdmin = "AdminNueva1";

    public WebApplicationFactory<Program> Fabrica { get; } = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
    {
        b.UseSetting("ConnectionStrings:Erp", cadenaConexion).UseSetting("Erp:ClaveAdministradorInicial", ClaveInicialAdmin);
        configurar?.Invoke(b);
    });

    private string? tokenAdmin;

    /// <summary>Cliente logueado como admin (la primera vez le cambia la clave inicial).</summary>
    public async Task<HttpClient> ComoAdminAsync()
    {
        var http = Fabrica.CreateClient();
        if (tokenAdmin is null)
        {
            // La base se comparte entre las pruebas de una clase: si otra ya cambió la clave, se usa la nueva.
            var yaCambiada = await http.PostAsJsonAsync("/auth/ingresar", new { usuario = "admin", clave = ClaveAdmin });
            if (yaCambiada.IsSuccessStatusCode)
            {
                tokenAdmin = (await yaCambiada.Content.ReadFromJsonAsync<Token>())!.AccessToken;
            }
        }

        if (tokenAdmin is null)
        {
            var inicial = await TokenAsync(http, "admin", ClaveInicialAdmin);
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", inicial);
            var cambio = await http.PostAsJsonAsync("/auth/cambiar-clave", new { claveActual = ClaveInicialAdmin, claveNueva = ClaveAdmin });
            cambio.EnsureSuccessStatusCode();
            tokenAdmin = (await cambio.Content.ReadFromJsonAsync<Token>())!.AccessToken;
        }

        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenAdmin);
        return http;
    }

    public async Task<HttpClient> ComoAsync(string usuario, string clave)
    {
        var http = Fabrica.CreateClient();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await TokenAsync(http, usuario, clave));
        return http;
    }

    public static async Task<string> TokenAsync(HttpClient http, string usuario, string clave)
    {
        var respuesta = await http.PostAsJsonAsync("/auth/ingresar", new { usuario, clave });
        respuesta.EnsureSuccessStatusCode();
        return (await respuesta.Content.ReadFromJsonAsync<Token>())!.AccessToken;
    }

    public ValueTask DisposeAsync() => Fabrica.DisposeAsync();

    private sealed record Token(string AccessToken);
}
