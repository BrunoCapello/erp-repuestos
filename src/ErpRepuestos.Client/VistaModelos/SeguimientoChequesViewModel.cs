using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Tesoreria;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Un cheque con su historia, con los textos de la pantalla y del papel.</summary>
public sealed class HistoriaCheque(SeguimientoChequeDto dato)
{
    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-AR");

    public SeguimientoChequeDto Dato { get; } = dato;

    public ChequeDto Cheque => Dato.Cheque;

    /// <summary>Para elegir entre varios con el mismo número.</summary>
    public string Resumen => $"{Cheque.Importe.ToString("C2", Cultura)} - {Cheque.FechaCheque:dd/MM/yyyy} - {Cheque.Banco}";

    public string Banco => CatalogoBancos.Texto(Cheque.Datos.CodigoBanco, Cheque.Banco);

    public string Sucursal => CatalogoBancos.Texto(Cheque.Datos.CodigoSucursal, Cheque.Datos.Sucursal);

    public string Tipo => (Cheque.Diferido ? "Diferido" : "Común") + (Cheque.Datos.Electronico ? " · Electrónico" : "")
        + (Cheque.Datos.NoALaOrden ? " · No a la orden" : "") + (Cheque.Datos.Cruzado ? " · Cruzado" : "");

    public string TipoIngreso => Cheque.Origen is null ? "Carga inicial" : "Pago de cliente";

    public string Cliente => $"{Cheque.ClienteCodigo} - {Cheque.RazonSocial}";

    /// <summary>A dónde fue, aunque después haya vuelto rechazado.</summary>
    public string Aplicacion => Dato.ComprobanteSalida is not null ? "Pago a proveedor"
        : Dato.Destinatario is not null ? "Depósito bancario"
        : Cheque.Estado == "Anulado" ? "Anulado con su cobro"
        : "En cartera";

    public string RotuloDestinatario => Dato.ComprobanteSalida is not null ? "Proveedor" : "Cuenta";

    public bool Salio => Dato.Destinatario is not null;

    public bool ConPago => Dato.ComprobanteSalida is not null;

    public bool Rechazado => Cheque.FechaRechazo is not null;

    public string TextoRechazado => Rechazado ? "SI" : "NO";

    public string DetalleRechazo => Rechazado ? $"{Cheque.FechaRechazo:dd/MM/yyyy} · {Cheque.EntidadRechazo} · {Cheque.MotivoRechazo}" : "";
}

/// <summary>
/// Seguimiento de cheques de terceros: se escribe el número y se ve con qué entró, qué comprobantes pagó y a dónde fue.
/// Si hay varios con ese número, se elige cuál.
/// </summary>
public sealed partial class SeguimientoChequesViewModel(IApiFondos api) : PestanaViewModel(Titulos.SeguimientoCheques, ""), IDependeDelModo
{
    [ObservableProperty]
    private string numero = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VariosEncontrados))]
    private IReadOnlyList<HistoriaCheque> encontrados = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HayCheque))]
    [NotifyCanExecuteChangedFor(nameof(ImprimirCommand))]
    private HistoriaCheque? elegido;

    [ObservableProperty]
    private string? error;

    public bool VariosEncontrados => Encontrados.Count > 1;

    public bool HayCheque => Elegido is not null;

    /// <summary>La imprime la ventana principal, que tiene los datos de la empresa.</summary>
    public event Action<HistoriaCheque>? ImpresionDeCheque;

    [RelayCommand]
    public async Task BuscarAsync()
    {
        if (string.IsNullOrWhiteSpace(Numero))
        {
            Mostrar([], "Escribí el número del cheque.");
            return;
        }

        var r = await api.SeguirChequesAsync(Numero);
        Mostrar(r.Valor ?? [], r.Error ?? (r.Valor is { Count: 0 } ? $"No hay ningún cheque de terceros con el número {Numero.Trim()}." : null));
    }

    /// <summary>Uno ya elegido en otra pantalla.</summary>
    public async Task VerAsync(ChequeDto cheque)
    {
        var r = await api.SeguirChequeAsync(cheque.Id);
        Mostrar(r.Valor is { } v ? [v] : [], r.Error);
    }

    private void Mostrar(IReadOnlyList<SeguimientoChequeDto> cheques, string? error)
    {
        Error = error;
        Encontrados = cheques.Select(c => new HistoriaCheque(c)).ToList();
        Elegido = Encontrados.Count > 0 ? Encontrados[0] : null;
        if (Elegido is { } e)
        {
            Numero = e.Cheque.NumeroCompleto;
        }
    }

    [RelayCommand(CanExecute = nameof(HayCheque))]
    public void Imprimir() => ImpresionDeCheque?.Invoke(Elegido!);
}
