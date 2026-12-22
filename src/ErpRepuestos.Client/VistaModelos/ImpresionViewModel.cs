using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Impresion;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Configuracion;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>
/// "Seleccionar dispositivo de impresión": se abre al cerrar un comprobante o con el botón Imprimir. Muestra cómo sale y
/// deja elegir plantilla, impresora y copias, o guardarlo en PDF o Excel.
/// </summary>
public sealed partial class ImpresionViewModel(IApiEmpresa api, IImpresora impresora, ClaseImpreso clase, Guid id) : ObservableObject, IExportable
{
    private ParaImprimirDto? datos;

    /// <summary>La ventana la saca de la pantalla.</summary>
    public event Action? Cerrada;

    [ObservableProperty]
    private string titulo = "Imprimir";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HayPlantillas))]
    private IReadOnlyList<string> plantillas = [];

    [ObservableProperty]
    private string? plantilla;

    public bool HayPlantillas => Plantillas.Count > 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HayImpresoras))]
    private IReadOnlyList<string> impresoras = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ImprimirCommand))]
    private string? impresoraElegida;

    public bool HayImpresoras => Impresoras.Count > 0;

    [ObservableProperty]
    private decimal? copias = 1;

    /// <summary>Las hojas en PNG, para la vista preliminar.</summary>
    [ObservableProperty]
    private IReadOnlyList<byte[]> hojas = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ImprimirCommand), nameof(VerPdfCommand))]
    private Impreso? impreso;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ImprimirCommand))]
    private bool ocupado;

    [ObservableProperty]
    private string? aviso;

    [ObservableProperty]
    private string? error;

    public async Task IniciarAsync()
    {
        var r = await api.ParaImprimirAsync(clase, id);
        if (!r.Correcto)
        {
            Error = r.Error;
            return;
        }

        datos = r.Valor!;
        Plantillas = ArmadorImpresos.Plantillas(datos);
        Plantilla = Plantillas[0];
        if (datos.Empresa.Nombre.Length == 0)
        {
            Aviso = "Faltan los datos de la empresa: se cargan en Configuración > Empresa > Datos de la empresa.";
        }

        Impresoras = await impresora.ListarAsync();
        ImpresoraElegida = Impresoras.FirstOrDefault();
    }

    partial void OnPlantillaChanged(string? value)
    {
        if (datos is not null && value is not null)
        {
            Impreso = ArmadorImpresos.Armar(datos, Plantillas.ToList().IndexOf(value));
            Titulo = $"{Impreso.Titulo} {Impreso.Numero}";
            Hojas = DibujanteImpreso.Imagenes(Impreso, 110);
        }
    }

    private bool PuedeImprimir() => Impreso is not null && ImpresoraElegida is not null && !Ocupado;

    [RelayCommand(CanExecute = nameof(PuedeImprimir))]
    public async Task ImprimirAsync()
    {
        Error = null;
        Ocupado = true;
        try
        {
            await impresora.ImprimirAsync(Impreso!, ImpresoraElegida!, (int)Math.Clamp(Copias ?? 1, 1, 20));
            Cerrar();
        }
        catch (Exception e)
        {
            // El sistema de impresión puede fallar de mil maneras (sin papel, apagada, sin permiso): se avisa y se puede reintentar.
            Error = "No se pudo imprimir: " + e.Message;
        }
        finally
        {
            Ocupado = false;
        }
    }

    private bool HayImpreso() => Impreso is not null;

    /// <summary>Abre el PDF en el visor de la PC: desde ahí también se puede imprimir o mandar.</summary>
    [RelayCommand(CanExecute = nameof(HayImpreso))]
    public async Task VerPdfAsync()
    {
        Error = null;
        try
        {
            var carpeta = Path.Combine(Path.GetTempPath(), "ErpRepuestos");
            Directory.CreateDirectory(carpeta);
            var archivo = Path.Combine(carpeta, Impreso!.NombreArchivo + ".pdf");
            await File.WriteAllBytesAsync(archivo, Pdf());
            impresora.Abrir(archivo);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            Error = "No se pudo abrir el PDF (¿ya está abierto?): " + e.Message;
        }
    }

    public byte[] Pdf() => DibujanteImpreso.Pdf(Impreso!);

    [RelayCommand]
    public void Cerrar() => Cerrada?.Invoke();

    /// <summary>El detalle, para Excel.</summary>
    public TablaExportable? Exportar() => Impreso is null ? null
        : new(Impreso.NombreArchivo, Impreso.Tablas[0].Columnas.Select(c => c.Titulo).ToList(), Impreso.Tablas[0].Filas.Select(f => f.ToArray<object?>()).ToList());
}
