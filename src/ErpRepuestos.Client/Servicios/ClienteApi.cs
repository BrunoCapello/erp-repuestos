using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace ErpRepuestos.Client.Servicios;

/// <summary>Habla con la API por HTTP y guarda el token de la sesión en memoria (nunca en disco).</summary>
public sealed class ClienteApi(HttpClient http) : IClienteApi
{
    public async Task<ResultadoApi<Sesion>> IngresarAsync(string usuario, string clave)
    {
        CerrarSesion();
        return await ObtenerTokenYSesionAsync(() => http.PostAsJsonAsync("/auth/ingresar", new { usuario, clave }));
    }

    public Task<ResultadoApi<Sesion>> CambiarClaveAsync(string claveActual, string claveNueva) =>
        ObtenerTokenYSesionAsync(() => http.PostAsJsonAsync("/auth/cambiar-clave", new { claveActual, claveNueva }));

    public async Task<string?> ObtenerReglasClaveAsync()
    {
        try
        {
            return (await http.GetFromJsonAsync<Reglas>("/auth/reglas-clave"))?.Descripcion;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            return null;
        }
    }

    public void CerrarSesion() => http.DefaultRequestHeaders.Authorization = null;

    private async Task<ResultadoApi<Sesion>> ObtenerTokenYSesionAsync(Func<Task<HttpResponseMessage>> pedido)
    {
        try
        {
            using var respuesta = await pedido();
            if (!respuesta.IsSuccessStatusCode)
            {
                return ResultadoApi<Sesion>.Falla(await LeerErrorAsync(respuesta));
            }

            var token = await respuesta.Content.ReadFromJsonAsync<Token>();
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token!.AccessToken);

            var sesion = await http.GetFromJsonAsync<Sesion>("/auth/yo");
            return ResultadoApi<Sesion>.Ok(sesion!);
        }
        catch (HttpRequestException)
        {
            return ResultadoApi<Sesion>.Falla($"No se pudo conectar con el servidor ({http.BaseAddress}).");
        }
        catch (TaskCanceledException)
        {
            return ResultadoApi<Sesion>.Falla("El servidor tardó demasiado en responder.");
        }
    }

    /// <summary>Saca un mensaje legible de una respuesta de error (problem details de ASP.NET).</summary>
    private static async Task<string> LeerErrorAsync(HttpResponseMessage respuesta)
    {
        try
        {
            using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
            var raiz = json.RootElement;
            if (raiz.TryGetProperty("errors", out var errores))
            {
                return string.Join("\n", errores.EnumerateObject()
                    .SelectMany(e => e.Value.EnumerateArray())
                    .Select(e => e.GetString()));
            }

            if (raiz.TryGetProperty("detail", out var detalle) && detalle.GetString() is { } texto)
            {
                return texto;
            }
        }
        catch (JsonException)
        {
        }

        return respuesta.StatusCode == HttpStatusCode.Unauthorized
            ? "Usuario o clave incorrectos."
            : $"Error del servidor ({(int)respuesta.StatusCode}).";
    }

    private sealed record Token(string AccessToken);

    private sealed record Reglas(string Descripcion);
}
