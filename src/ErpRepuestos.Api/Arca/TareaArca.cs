using ErpRepuestos.Infrastructure.Arca;

namespace ErpRepuestos.Api.Arca;

/// <summary>Vuelve a pedir el CAE de los comprobantes que se hicieron mientras ARCA no respondía.</summary>
public sealed class TareaArca(IServiceScopeFactory alcances, ILogger<TareaArca> registro) : BackgroundService
{
    private static readonly TimeSpan Cada = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var reloj = new PeriodicTimer(Cada);
        while (await reloj.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var alcance = alcances.CreateAsyncScope();
                if (await alcance.ServiceProvider.GetRequiredService<ServicioArca>().PedirPendientesAsync(ct: stoppingToken) is > 0 and var hechos)
                {
                    registro.LogInformation("ARCA autorizó {Cantidad} comprobantes que esperaban.", hechos);
                }
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                registro.LogError(e, "No se pudo pedir el CAE de los comprobantes que esperan.");
            }
        }
    }
}
