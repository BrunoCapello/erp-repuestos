using System.Net.Http.Headers;
using System.Text;

namespace ErpRepuestos.Infrastructure.Arca;

/// <summary>No se pudo hablar con ARCA: no se sabe si el pedido llegó.</summary>
public sealed class ArcaSinConexionException(string mensaje, Exception? causa = null) : Exception(mensaje, causa);

/// <summary>Lleva un pedido SOAP y trae la respuesta. En las pruebas se reemplaza por un ARCA simulado.</summary>
public interface ITransporteArca
{
    /// <returns>El XML de la respuesta, también si es un error de SOAP.</returns>
    /// <exception cref="ArcaSinConexionException" />
    Task<string> EnviarAsync(string url, string accion, string sobre, CancellationToken ct);
}

public sealed class TransporteArcaHttp : ITransporteArca, IDisposable
{
    private readonly HttpClient http = new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) }) { Timeout = TimeSpan.FromSeconds(30) };

    public async Task<string> EnviarAsync(string url, string accion, string sobre, CancellationToken ct)
    {
        try
        {
            using var contenido = new StringContent(sobre, Encoding.UTF8);
            contenido.Headers.ContentType = new MediaTypeHeaderValue("text/xml") { CharSet = "utf-8" };
            using var pedido = new HttpRequestMessage(HttpMethod.Post, url) { Content = contenido };
            pedido.Headers.TryAddWithoutValidation("SOAPAction", $"\"{accion}\"");
            using var respuesta = await http.SendAsync(pedido, ct);
            var texto = await respuesta.Content.ReadAsStringAsync(ct);

            // Los errores de SOAP vienen con 500 y el motivo adentro; una página HTML es que el servicio está caído.
            return respuesta.IsSuccessStatusCode || texto.Contains("Envelope", StringComparison.Ordinal)
                ? texto
                : throw new ArcaSinConexionException($"ARCA respondió {(int)respuesta.StatusCode}.");
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException)
        {
            throw new ArcaSinConexionException("ARCA no responde.", e);
        }
    }

    public void Dispose() => http.Dispose();
}
