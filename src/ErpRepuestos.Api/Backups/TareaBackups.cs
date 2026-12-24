using ErpRepuestos.Infrastructure.Backups;

namespace ErpRepuestos.Api.Backups;

/// <summary>Hace el backup del día a la hora configurada, o apenas se prende la PC si a esa hora estaba apagada.</summary>
public sealed class TareaBackups(IServiceScopeFactory alcances, ILogger<TareaBackups> registro) : BackgroundService
{
    private static readonly TimeSpan Cada = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var reloj = new PeriodicTimer(Cada);
        while (await reloj.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var alcance = alcances.CreateAsyncScope();
                if (await alcance.ServiceProvider.GetRequiredService<ServicioBackups>().HacerSiCorrespondeAsync(stoppingToken) is { } r)
                {
                    if (r.Correcto)
                    {
                        registro.LogInformation("Backup hecho en {Carpeta}.", r.Valor!.Carpeta);
                    }
                    else
                    {
                        registro.LogError("{Error}", string.Join(" ", r.Errores!.SelectMany(e => e.Value)));
                    }
                }
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // Una falla (la base caída, por ejemplo) no puede dejar al servidor sin backups hasta que se reinicie.
                registro.LogError(e, "No se pudo revisar si corresponde hacer el backup.");
            }
        }
    }
}
