using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Impresion;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Configuracion;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>
/// "Seleccionar dispositivo de impresión": se abre al cerrar un comprobante o con el botón Imprimir. Muestra cómo sale y
/// deja elegir plantilla, impresora y copias, o guardarlo en PDF, Excel, CSV o TXT.
/// </summary>
public sealed partial class ImpresionViewModel(IApiEmpresa api, IImpresora impresora, ClaseImpreso clase, Guid id) : ObservableObject
{
    /// <summary>La lista de precios completa pasa las 70 hojas: dibujarlas todas en pantalla tarda y ocupa mucha memoria.</summary>
    public const int MaximoVistaPrevia = 20;

    private readonly IDocumentoImprimible? armado;

    /// <summary>Para algo que ya viene armado (las etiquetas).</summary>
    public ImpresionViewModel(IApiEmpresa api, IImpresora impresora, IDocumentoImprimible documento)
        : this(api, impresora, default, default) => armado = documento;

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
    [NotifyPropertyChangedFor(nameof(PuedeExportar))]
    private IDocumentoImprimible? impreso;

    /// <summary>Las etiquetas no tienen una tabla para llevar a Excel.</summary>
    public bool PuedeExportar => Impreso is Client.Impresion.Impreso;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ImprimirCommand))]
    private bool ocupado;

    [ObservableProperty]
    private string? aviso;

    [ObservableProperty]
    private string? error;

    public async Task IniciarAsync()
    {
        if (armado is not null)
        {
            Mostrar(armado);
            await BuscarImpresorasAsync();
            return;
        }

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

        await BuscarImpresorasAsync();
    }

    private async Task BuscarImpresorasAsync()
    {
        Impresoras = await impresora.ListarAsync();
        ImpresoraElegida = Impresoras.FirstOrDefault();
    }

    private void Mostrar(IDocumentoImprimible documento)
    {
        Impreso = documento;
        Titulo = documento.Nombre;
        var hojasEnTotal = documento.CantidadHojas;
        if (hojasEnTotal > MaximoVistaPrevia)
        {
            Aviso = $"Se muestran las primeras {MaximoVistaPrevia} de {hojasEnTotal} hojas. Al imprimir o guardar salen todas.";
        }

        Hojas = documento.Imagenes(110, MaximoVistaPrevia);
    }

    partial void OnPlantillaChanged(string? value)
    {
        if (datos is not null && value is not null)
        {
            Mostrar(ArmadorImpresos.Armar(datos, Plantillas.ToList().IndexOf(value)));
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

    public byte[] Pdf() => Impreso!.Pdf();

    [RelayCommand]
    public void Cerrar() => Cerrada?.Invoke();

    /// <summary>El detalle en un .xlsx, con los importes como números.</summary>
    public byte[]? Excel() => Detalle() is { } t ? LibroExcel.Armar(t) : null;

    public byte[]? Csv() => Detalle() is { } t ? Exportador.EnUtf8(Exportador.Csv(t)) : null;

    /// <summary>El comprobante completo en texto simple.</summary>
    public byte[]? Txt() => Impreso is Client.Impresion.Impreso i ? Exportador.EnUtf8(TextoImpreso.Armar(i)) : null;

    private TablaExportable? Detalle()
    {
        if (Impreso is not Client.Impresion.Impreso i)
        {
            return null;
        }

        var tabla = i.Tablas[0];
        return new(i.NombreArchivo, tabla.Columnas.Select(c => c.Titulo).ToList(),
            tabla.Filas.Select(f => f.Select((texto, n) => tabla.Columnas[n].Derecha ? Numero(texto) : texto).ToArray()).ToList());
    }

    /// <summary>"$ 1.234,50" → 1234,50. Lo que no es un número queda como está.</summary>
    private static object? Numero(string texto) =>
        decimal.TryParse(texto.Replace("U$S", "").Replace("$", "").Replace(" ", "").Replace("\u00A0", ""), NumberStyles.Number, CultureInfo.GetCultureInfo("es-AR"), out var n) ? n : texto;
}
