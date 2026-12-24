using System.ComponentModel;
using System.Diagnostics;
using Npgsql;

namespace ErpRepuestos.Infrastructure.Backups;

/// <summary>
/// Corre pg_dump y pg_restore, que vienen con PostgreSQL. Si la base está en un contenedor de Docker usa los de adentro, que son
/// siempre de la misma versión que el servidor; si no, los instalados en la PC.
/// </summary>
public static class ProgramasPostgres
{
    /// <summary>La base entera, en el formato propio de PostgreSQL (ya comprimido).</summary>
    public static async Task CopiarAsync(string cadenaConexion, Func<Stream, Task> leer, CancellationToken ct = default) =>
        await CorrerAsync("pg_dump", ["--format=custom", "--no-owner", "--no-privileges"], cadenaConexion, async p =>
        {
            p.StandardInput.Close();
            await leer(p.StandardOutput.BaseStream);
        }, ct);

    /// <summary>Todo en una transacción: si algo falla, la base queda como estaba.</summary>
    public static async Task RestaurarAsync(string cadenaConexion, Func<Stream, Task> escribir, CancellationToken ct = default) =>
        await CorrerAsync("pg_restore", ["--no-owner", "--no-privileges", "--exit-on-error", "--single-transaction"], cadenaConexion, async p =>
        {
            await escribir(p.StandardInput.BaseStream);
            p.StandardInput.Close();
        }, ct);

    private static async Task CorrerAsync(string programa, string[] opciones, string cadenaConexion, Func<Process, Task> usar, CancellationToken ct)
    {
        var conexion = new NpgsqlConnectionStringBuilder(cadenaConexion);
        var contenedor = await ContenedorAsync(conexion, ct);
        string[] argumentos = contenedor is null
            ? [.. opciones, "-h", conexion.Host!, "-p", conexion.Port.ToString(), "-U", conexion.Username!, "-d", conexion.Database!]
            : ["exec", "-i", contenedor, programa, .. opciones, "-U", conexion.Username!, "-d", conexion.Database!];

        using var proceso = Iniciar(contenedor is null ? Ubicar(programa) : "docker", argumentos, conexion.Password)
            ?? throw new InvalidOperationException($"No se encontró {programa}. Viene con PostgreSQL: instalalo en la PC donde corre el servidor o usá la base en Docker.");
        var errores = proceso.StandardError.ReadToEndAsync(ct);
        Exception? falla = null;
        try
        {
            await usar(proceso);
        }
        catch (Exception e) when (e is IOException or InvalidDataException)
        {
            // Si el programa cortó, lo que explica el problema es lo que él mismo escribió.
            falla = e;
            proceso.StandardInput.Close();
        }
        catch
        {
            Cortar(proceso);
            throw;
        }

        if (falla is not null)
        {
            // Nunca se deja terminar bien algo que quedó por la mitad.
            await Task.WhenAny(proceso.WaitForExitAsync(ct), Task.Delay(TimeSpan.FromSeconds(5), ct));
            Cortar(proceso);
        }

        await proceso.WaitForExitAsync(ct);
        var detalle = (await errores).Trim();
        if (falla is InvalidDataException)
        {
            throw falla;
        }

        if (proceso.ExitCode != 0)
        {
            throw new InvalidOperationException($"{programa} no pudo terminar: {(detalle.Length > 0 ? detalle : falla?.Message ?? $"código {proceso.ExitCode}")}", falla);
        }

        if (falla is not null)
        {
            throw falla;
        }
    }

    private static void Cortar(Process proceso)
    {
        if (!proceso.HasExited)
        {
            proceso.Kill(entireProcessTree: true);
        }
    }

    /// <summary>El contenedor que publica el puerto de la base, si es de esta PC.</summary>
    private static async Task<string?> ContenedorAsync(NpgsqlConnectionStringBuilder conexion, CancellationToken ct)
    {
        if (conexion.Host is not ("localhost" or "127.0.0.1" or "::1"))
        {
            return null;
        }

        using var docker = Iniciar("docker", ["ps", "--filter", $"publish={conexion.Port}", "--format", "{{.Names}}"], null);
        if (docker is null)
        {
            return null;
        }

        docker.StandardInput.Close();
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limite.CancelAfter(TimeSpan.FromSeconds(15));
        try
        {
            var errores = docker.StandardError.ReadToEndAsync(limite.Token);
            var nombres = await docker.StandardOutput.ReadToEndAsync(limite.Token);
            await errores;
            await docker.WaitForExitAsync(limite.Token);
            return docker.ExitCode == 0 ? nombres.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() : null;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            Cortar(docker);
            return null;
        }
    }

    /// <summary>En Windows PostgreSQL no se agrega solo al PATH: se busca la versión más nueva instalada.</summary>
    private static string Ubicar(string programa)
    {
        if (!OperatingSystem.IsWindows())
        {
            return programa;
        }

        var raiz = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PostgreSQL");
        return (Directory.Exists(raiz) ? Directory.GetDirectories(raiz) : [])
            .OrderByDescending(c => int.TryParse(Path.GetFileName(c), out var version) ? version : 0)
            .Select(c => Path.Combine(c, "bin", programa + ".exe"))
            .FirstOrDefault(File.Exists) ?? programa;
    }

    /// <returns>null si el programa no está instalado.</returns>
    private static Process? Iniciar(string programa, IEnumerable<string> argumentos, string? clave)
    {
        var datos = new ProcessStartInfo(programa)
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
        };
        foreach (var a in argumentos)
        {
            datos.ArgumentList.Add(a);
        }

        if (clave is not null)
        {
            // Nunca como argumento: se vería en la lista de procesos.
            datos.Environment["PGPASSWORD"] = clave;
        }

        try
        {
            return Process.Start(datos);
        }
        catch (Win32Exception)
        {
            return null;
        }
    }
}
