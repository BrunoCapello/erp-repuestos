using System.Globalization;
using System.Security.Cryptography;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Domain.Configuracion;
using ErpRepuestos.Infrastructure.Comun;
using ErpRepuestos.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ErpRepuestos.Infrastructure.Backups;

/// <summary>Copias cifradas de toda la base (con fotos), en una o dos carpetas de la PC donde corre el servidor.</summary>
public sealed class ServicioBackups(ErpDbContext contexto, TimeProvider reloj)
{
    public const string Extension = ".erpbak";

    /// <summary>Si pasan más días sin un backup, se avisa en Inicio.</summary>
    public const int DiasParaAvisar = 2;

    private const int LargoMinimoClave = 8;
    private const string FormatoFecha = "yyyy-MM-dd-HHmmss";

    private static readonly TimeSpan EsperaTrasFallar = TimeSpan.FromHours(1);

    /// <summary>De a uno: el automático y el del botón podrían coincidir.</summary>
    private static readonly SemaphoreSlim Turno = new(1, 1);

    public async Task<EstadoBackupsDto> ObtenerAsync(CancellationToken ct = default) => ADto(await LeerAsync(ct));

    public async Task<Resultado<EstadoBackupsDto>> GuardarAsync(GuardarBackupsDto d, CancellationToken ct = default)
    {
        var carpeta = d.Carpeta.Trim();
        var segunda = string.IsNullOrWhiteSpace(d.SegundaCarpeta) ? null : d.SegundaCarpeta.Trim();
        if (ProblemaCon(carpeta) is { } problema)
        {
            return Invalido("carpeta", problema);
        }

        if (segunda is not null && ProblemaCon(segunda) is { } otro)
        {
            return Invalido("segundaCarpeta", otro);
        }

        if (segunda is not null && string.Equals(Path.GetFullPath(carpeta), Path.GetFullPath(segunda), StringComparison.OrdinalIgnoreCase))
        {
            return Invalido("segundaCarpeta", "La segunda carpeta tiene que ser otra.");
        }

        if (d.DiasConservar is < 1 or > 3650)
        {
            return Invalido("diasConservar", "Los días a conservar van de 1 a 3650.");
        }

        var config = await contexto.ConfiguracionesBackups.OrderBy(c => c.CreadoEn).FirstOrDefaultAsync(ct);
        if (string.IsNullOrEmpty(d.Clave) ? config is null : d.Clave.Length < LargoMinimoClave)
        {
            return Invalido("clave", $"Escribí una clave de {LargoMinimoClave} caracteres o más.");
        }

        if (config is null)
        {
            contexto.ConfiguracionesBackups.Add(config = new ConfiguracionBackups());
        }

        config.Carpeta = carpeta;
        config.SegundaCarpeta = segunda;
        config.Hora = d.Hora;
        config.DiasConservar = d.DiasConservar;
        config.UltimoError = null;
        if (!string.IsNullOrEmpty(d.Clave))
        {
            config.Sal = RandomNumberGenerator.GetBytes(CifradoBackups.LargoSal);
            config.Llave = CifradoBackups.Derivar(d.Clave, config.Sal);
        }

        await contexto.SaveChangesAsync(ct);
        return Resultado<EstadoBackupsDto>.Ok(ADto(config));
    }

    /// <summary>Lo llama el servidor cada pocos minutos.</summary>
    /// <returns>null si todavía no corresponde.</returns>
    public async Task<Resultado<EstadoBackupsDto>?> HacerSiCorrespondeAsync(CancellationToken ct = default) =>
        await LeerAsync(ct) is { } config && config.Corresponde(reloj.GetLocalNow(), EsperaTrasFallar) ? await HacerAsync(ct) : null;

    public async Task<Resultado<EstadoBackupsDto>> HacerAsync(CancellationToken ct = default)
    {
        if (await LeerAsync(ct) is not { } config)
        {
            return Invalido("carpeta", "Primero guardá la carpeta y la clave.");
        }

        if (!await Turno.WaitAsync(TimeSpan.Zero, ct))
        {
            return Invalido("backup", "Ya se está haciendo un backup.");
        }

        bool hecho;
        string? error;
        try
        {
            (hecho, error) = await HacerAsync(config, ct);
        }
        finally
        {
            Turno.Release();
        }

        return hecho ? Resultado<EstadoBackupsDto>.Ok(await ObtenerAsync(ct)) : Invalido("backup", $"No se pudo hacer el backup. {error}");
    }

    private async Task<(bool Hecho, string? Error)> HacerAsync(ConfiguracionBackups config, CancellationToken ct)
    {
        var ahora = reloj.GetLocalNow();
        string? error = null;
        var hecho = false;
        try
        {
            var archivo = await CopiarAsync(config, ahora, ct);
            hecho = true;
            BorrarViejos(config.Carpeta, config.DiasConservar, ahora);
            if (config.SegundaCarpeta is not null)
            {
                Duplicar(archivo, config.SegundaCarpeta);
                BorrarViejos(config.SegundaCarpeta, config.DiasConservar, ahora);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            error = hecho ? $"El backup se hizo, pero falló la segunda carpeta o el borrado de los viejos: {e.Message}" : e.Message;
            error = error.Length > 1000 ? error[..1000] : error;
        }

        // Directo a la tabla: no es un cambio de nadie, no va a la auditoría.
        var correcto = hecho ? ahora.ToUniversalTime() : config.UltimoCorrecto;
        await contexto.ConfiguracionesBackups.Where(c => c.Id == config.Id).ExecuteUpdateAsync(s => s
            .SetProperty(c => c.UltimoIntento, ahora.ToUniversalTime())
            .SetProperty(c => c.UltimoCorrecto, correcto)
            .SetProperty(c => c.UltimoError, error), ct);
        return (hecho, error);
    }

    /// <summary>Carga un backup en una base nueva o vacía. Nunca pisa una que tenga datos.</summary>
    /// <exception cref="InvalidOperationException">La base ya tiene tablas, o falló PostgreSQL.</exception>
    /// <exception cref="InvalidDataException">La clave no es, o el archivo está dañado.</exception>
    public static async Task RestaurarAsync(string archivo, string clave, string cadenaConexion, CancellationToken ct = default)
    {
        var destino = new NpgsqlConnectionStringBuilder(cadenaConexion) { Pooling = false };
        var nombre = destino.Database!;
        var creada = false;
        await using (var servidor = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(destino.ConnectionString) { Database = "postgres" }.ConnectionString))
        {
            await servidor.OpenAsync(ct);
            await using var existe = new NpgsqlCommand("SELECT count(*) FROM pg_database WHERE datname = $1", servidor) { Parameters = { new() { Value = nombre } } };
            if ((long)(await existe.ExecuteScalarAsync(ct))! == 0)
            {
                await using var crear = new NpgsqlCommand($"CREATE DATABASE {Comillas(nombre)}", servidor);
                await crear.ExecuteNonQueryAsync(ct);
                creada = true;
            }
        }

        if (!creada)
        {
            await using var conexion = new NpgsqlConnection(destino.ConnectionString);
            await conexion.OpenAsync(ct);
            await using var tablas = new NpgsqlCommand("SELECT count(*) FROM information_schema.tables WHERE table_schema = 'public'", conexion);
            if ((long)(await tablas.ExecuteScalarAsync(ct))! > 0)
            {
                throw new InvalidOperationException($"La base {nombre} ya tiene datos y no se pisa. Poné otro nombre en Database= (se crea sola).");
            }
        }

        try
        {
            await using var entrada = File.OpenRead(archivo);
            await ProgramasPostgres.RestaurarAsync(destino.ConnectionString, s => CifradoBackups.DescifrarAsync(entrada, s, clave, ct), ct);
        }
        catch when (creada)
        {
            await using var servidor = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(destino.ConnectionString) { Database = "postgres" }.ConnectionString);
            await servidor.OpenAsync(CancellationToken.None);
            await using var borrar = new NpgsqlCommand($"DROP DATABASE IF EXISTS {Comillas(nombre)} WITH (FORCE)", servidor);
            await borrar.ExecuteNonQueryAsync(CancellationToken.None);
            throw;
        }
    }

    private static string Comillas(string nombre) => $"\"{nombre.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";

    private Task<ConfiguracionBackups?> LeerAsync(CancellationToken ct) =>
        contexto.ConfiguracionesBackups.AsNoTracking().OrderBy(c => c.CreadoEn).FirstOrDefaultAsync(ct);

    private string NombreBase => contexto.Database.GetDbConnection().Database;

    private async Task<string> CopiarAsync(ConfiguracionBackups config, DateTimeOffset ahora, CancellationToken ct)
    {
        Directory.CreateDirectory(config.Carpeta);
        var definitivo = Path.Combine(config.Carpeta, $"{NombreBase}-{ahora.ToString(FormatoFecha, CultureInfo.InvariantCulture)}{Extension}");
        var parcial = definitivo + ".parcial";
        try
        {
            await using (var salida = File.Create(parcial))
            {
                await ProgramasPostgres.CopiarAsync(contexto.Database.GetConnectionString()!, s => CifradoBackups.CifrarAsync(s, salida, config.Llave, config.Sal, ct), ct);
                salida.Flush(flushToDisk: true);
            }

            // Recién con el nombre definitivo cuando está entero: uno cortado nunca parece bueno.
            File.Move(parcial, definitivo, overwrite: true);
            return definitivo;
        }
        finally
        {
            File.Delete(parcial);
        }
    }

    private static void Duplicar(string archivo, string carpeta)
    {
        Directory.CreateDirectory(carpeta);
        var definitivo = Path.Combine(carpeta, Path.GetFileName(archivo));
        File.Copy(archivo, definitivo + ".parcial", overwrite: true);
        File.Move(definitivo + ".parcial", definitivo, overwrite: true);
    }

    private void BorrarViejos(string carpeta, int dias, DateTimeOffset ahora)
    {
        foreach (var viejo in Archivos(carpeta).Where(b => b.Fecha < ahora.AddDays(-dias)))
        {
            File.Delete(Path.Combine(carpeta, viejo.Archivo));
        }
    }

    /// <summary>Solo los de esta base: la fecha sale del nombre, porque la del archivo cambia al copiarlo.</summary>
    private IEnumerable<BackupDto> Archivos(string carpeta)
    {
        var prefijo = NombreBase + "-";
        foreach (var archivo in new DirectoryInfo(carpeta).EnumerateFiles($"{prefijo}*{Extension}"))
        {
            if (archivo.Name.Length == prefijo.Length + FormatoFecha.Length + Extension.Length
                && DateTime.TryParseExact(archivo.Name.AsSpan(prefijo.Length, FormatoFecha.Length), FormatoFecha, CultureInfo.InvariantCulture, DateTimeStyles.None, out var fecha))
            {
                yield return new BackupDto(archivo.Name, new DateTimeOffset(fecha, reloj.LocalTimeZone.GetUtcOffset(fecha)), archivo.Length);
            }
        }
    }

    private EstadoBackupsDto ADto(ConfiguracionBackups? c)
    {
        if (c is null)
        {
            var nueva = new ConfiguracionBackups();
            return new EstadoBackupsDto(false, "", null, nueva.Hora, nueva.DiasConservar, null, null, []);
        }

        IReadOnlyList<BackupDto> hay = [];
        try
        {
            hay = Archivos(c.Carpeta).OrderByDescending(b => b.Fecha).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // La carpeta todavía no existe o no está a mano (un pendrive): la lista queda vacía.
        }

        return new EstadoBackupsDto(true, c.Carpeta, c.SegundaCarpeta, c.Hora, c.DiasConservar, c.UltimoCorrecto, c.UltimoError, hay, Turno.CurrentCount == 0);
    }

    /// <summary>Prueba escribir, para avisar ahora y no la primera noche.</summary>
    private static string? ProblemaCon(string carpeta)
    {
        if (!Path.IsPathFullyQualified(carpeta))
        {
            return @"Escribí la carpeta completa, por ejemplo C:\Backups.";
        }

        try
        {
            Directory.CreateDirectory(carpeta);
            var prueba = Path.Combine(carpeta, Path.GetRandomFileName());
            File.WriteAllText(prueba, "");
            File.Delete(prueba);
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return $"No se puede escribir en {carpeta}: {e.Message}";
        }
    }

    private static Resultado<EstadoBackupsDto> Invalido(string campo, string mensaje) => Resultado<EstadoBackupsDto>.Invalido(campo, mensaje);
}
