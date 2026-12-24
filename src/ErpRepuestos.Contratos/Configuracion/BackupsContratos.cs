namespace ErpRepuestos.Contratos.Configuracion;

public sealed record BackupDto(string Archivo, DateTimeOffset Fecha, long Tamano);

/// <param name="Configurado">Falso hasta que se guarda una carpeta y una clave.</param>
/// <param name="UltimoError">Qué falló la última vez.</param>
/// <param name="Backups">Los que hay en la carpeta, del más nuevo al más viejo.</param>
public sealed record EstadoBackupsDto(
    bool Configurado,
    string Carpeta,
    string? SegundaCarpeta,
    TimeOnly Hora,
    int DiasConservar,
    DateTimeOffset? UltimoCorrecto,
    string? UltimoError,
    IReadOnlyList<BackupDto> Backups,
    bool EnCurso = false);

/// <param name="Clave">Vacía: sigue la que estaba.</param>
public sealed record GuardarBackupsDto(string Carpeta, string? SegundaCarpeta, TimeOnly Hora, int DiasConservar, string? Clave);
