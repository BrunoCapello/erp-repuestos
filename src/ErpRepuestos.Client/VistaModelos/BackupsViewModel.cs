using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Configuracion;

namespace ErpRepuestos.Client.VistaModelos;

public sealed record FilaBackup(string Fecha, string Tamano, string Archivo);

/// <summary>Dónde y a qué hora se hace el backup automático, y los que hay.</summary>
public sealed partial class BackupsViewModel(IApiEmpresa api) : PestanaViewModel(Titulos.Backups, "Copias de seguridad automáticas.")
{
    /// <summary>Cada cuánto se pregunta si terminó uno que tarda.</summary>
    public TimeSpan Consulta { get; init; } = TimeSpan.FromSeconds(2);

    [ObservableProperty]
    private string carpeta = "";

    [ObservableProperty]
    private string segundaCarpeta = "";

    [ObservableProperty]
    private string hora = "";

    [ObservableProperty]
    private string dias = "";

    [ObservableProperty]
    private string clave = "";

    [ObservableProperty]
    private string repetirClave = "";

    [ObservableProperty]
    private string avisoClave = "";

    [ObservableProperty]
    private string estado = "";

    /// <summary>No hay ninguno o el último falló.</summary>
    [ObservableProperty]
    private bool conProblema;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(HacerAhoraCommand))]
    private bool configurado;

    [ObservableProperty]
    private string? error;

    [ObservableProperty]
    private string? mensaje;

    public ObservableCollection<FilaBackup> Backups { get; } = [];

    public async Task IniciarAsync()
    {
        var r = await api.BackupsAsync();
        Error = r.Error;
        if (r.Valor is { } e)
        {
            (Carpeta, SegundaCarpeta, Hora, Dias) = (e.Carpeta, e.SegundaCarpeta ?? "", e.Hora.ToString("HH:mm", CultureInfo.InvariantCulture), e.DiasConservar.ToString());
            Mostrar(e);
        }
    }

    [RelayCommand]
    private async Task GuardarAsync()
    {
        (Error, Mensaje) = (null, null);
        // También sin los dos puntos: 1330.
        var escrita = Hora.Trim();
        if (escrita.Length is 3 or 4 && escrita.All(char.IsAsciiDigit))
        {
            escrita = escrita.Insert(escrita.Length - 2, ":");
        }

        if (!TimeOnly.TryParseExact(escrita, ["H:mm", "%H"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var cuando))
        {
            Error = "La hora va así: 13:00.";
            return;
        }

        if (!int.TryParse(Dias.Trim(), out var conservar))
        {
            Error = "Escribí cuántos días se conservan.";
            return;
        }

        if (Clave != RepetirClave)
        {
            Error = "Las dos claves no son iguales.";
            return;
        }

        var r = await api.GuardarBackupsAsync(new GuardarBackupsDto(Carpeta, SegundaCarpeta, cuando, conservar, Clave));
        if (r.Valor is not { } e)
        {
            Error = r.Error;
            return;
        }

        (Clave, RepetirClave) = ("", "");
        Hora = e.Hora.ToString("HH:mm", CultureInfo.InvariantCulture);
        Mostrar(e);
        Mensaje = e.UltimoCorrecto is null ? "Guardado. El primer backup se hace solo en un minuto." : "Guardado.";
    }

    [RelayCommand(CanExecute = nameof(Configurado))]
    private async Task HacerAhoraAsync()
    {
        (Error, Mensaje) = (null, "Haciendo el backup…");
        var r = await api.HacerBackupAsync();
        while (r.Valor is { EnCurso: true })
        {
            await Task.Delay(Consulta);
            r = await api.BackupsAsync();
        }

        (Error, Mensaje) = (r.Error, r.Valor is { UltimoError: null } ? "Backup hecho." : null);

        // También si falló, para mostrar qué pasó.
        if ((r.Valor ?? (await api.BackupsAsync()).Valor) is { } e)
        {
            Mostrar(e);
        }
    }

    private void Mostrar(EstadoBackupsDto e)
    {
        Configurado = e.Configurado;
        ConProblema = e.UltimoCorrecto is null || e.UltimoError is not null;
        var ultimo = e.UltimoCorrecto is { } fecha ? $"Último backup: {fecha.ToLocalTime():dd/MM/yyyy HH:mm}." : "Todavía no hay ningún backup.";
        Estado = e.UltimoError is null ? ultimo : $"{ultimo} {e.UltimoError}";
        AvisoClave = e.Configurado
            ? "Ya hay una clave cargada. Si la cambiás, los backups anteriores se siguen abriendo con la vieja."
            : "De 8 caracteres o más. Anotala fuera de esta PC: sin ella el backup no se puede abrir, y no hay forma de recuperarla.";
        Backups.Clear();
        foreach (var b in e.Backups)
        {
            Backups.Add(new FilaBackup(b.Fecha.ToString("dd/MM/yyyy HH:mm"), $"{b.Tamano / 1024m / 1024m:N1} MB", b.Archivo));
        }
    }
}
