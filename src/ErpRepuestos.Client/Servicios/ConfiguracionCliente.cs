using System.Text.Json;

namespace ErpRepuestos.Client.Servicios;

/// <summary>
/// Dirección del servidor. Se toma, en este orden, de la variable de entorno ERP_API_URL,
/// del archivo erp.config.json junto al ejecutable ({ "ApiUrl": "http://servidor:5080" })
/// o, si no hay nada, de http://localhost:5080.
/// </summary>
public sealed record ConfiguracionCliente(Uri ApiUrl)
{
    public static ConfiguracionCliente Cargar()
    {
        var desdeEntorno = Environment.GetEnvironmentVariable("ERP_API_URL");
        if (!string.IsNullOrWhiteSpace(desdeEntorno))
        {
            return new(new Uri(desdeEntorno));
        }

        var archivo = Path.Combine(AppContext.BaseDirectory, "erp.config.json");
        if (File.Exists(archivo))
        {
            using var json = JsonDocument.Parse(File.ReadAllText(archivo));
            if (json.RootElement.TryGetProperty("ApiUrl", out var url) && url.GetString() is { Length: > 0 } texto)
            {
                return new(new Uri(texto));
            }
        }

        return new(new Uri("http://localhost:5080"));
    }
}
