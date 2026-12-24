using ErpRepuestos.Api.Tesoreria;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Infrastructure.Backups;

namespace ErpRepuestos.Api.Backups;

public static class EndpointsBackups
{
    /// <summary>Lo que espera el pedido antes de contestar "sigue en curso": menos que el límite del programa cliente.</summary>
    private static readonly TimeSpan Espera = TimeSpan.FromSeconds(10);

    public static void MapearBackups(this IEndpointRouteBuilder app)
    {
        var backups = app.MapGroup("/configuracion/backups").RequireAuthorization(Permisos.ConfiguracionEmpresa);
        backups.MapGet("/", (ServicioBackups s, CancellationToken ct) => s.ObtenerAsync(ct));
        backups.MapPut("/", async (GuardarBackupsDto datos, ServicioBackups s, CancellationToken ct) => Respuestas.De(await s.GuardarAsync(datos, ct)));
        backups.MapPost("/hacer", async (IServiceScopeFactory alcances, ServicioBackups s, CancellationToken ct) =>
        {
            // Aparte del pedido: si se corta la conexión, el backup termina igual.
            var tarea = Task.Run(async () =>
            {
                await using var alcance = alcances.CreateAsyncScope();
                return await alcance.ServiceProvider.GetRequiredService<ServicioBackups>().HacerAsync(CancellationToken.None);
            }, CancellationToken.None);
            return await Task.WhenAny(tarea, Task.Delay(Espera, ct)) == tarea ? Respuestas.De(await tarea) : Results.Ok(await s.ObtenerAsync(ct));
        });
    }
}
