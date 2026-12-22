using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Ventas;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Un renglón de "Movimientos de caja": un medio de pago con sus datos.</summary>
public sealed partial class RenglonMedio(MedioPago medio) : ObservableObject
{
    public MedioPago Medio { get; } = medio;

    public string Nombre => Medio switch
    {
        MedioPago.Dolares => "Dólares",
        _ => Medio.Nombre(),
    };

    public bool EsDolares => Medio == MedioPago.Dolares;

    public bool EsTarjeta => Medio == MedioPago.Tarjeta;

    public bool EsTransferencia => Medio == MedioPago.Transferencia;

    public bool EsCheque => Medio == MedioPago.Cheque;

    public bool EsRetencion => Medio == MedioPago.Retencion;

    /// <summary>Efectivo y dólares van una sola vez; de los demás puede haber varios.</summary>
    public bool SePuedeRepetir => Medio is not (MedioPago.Efectivo or MedioPago.Dolares);

    /// <summary>Lo que se escribe: pesos, o dólares en el renglón de dólares.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Importe))]
    private decimal? monto;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Importe))]
    private decimal? cotizacion;

    /// <summary>En pesos.</summary>
    public decimal Importe => EsDolares ? CalculadoraComprobante.Redondear((Monto ?? 0) * (Cotizacion ?? 0)) : Monto ?? 0;

    /// <summary>Tarjeta y plan, cuenta, banco o impuesto.</summary>
    [ObservableProperty]
    private string detalle = "";

    /// <summary>Cupón, número de cheque, de transferencia o de certificado.</summary>
    [ObservableProperty]
    private string numero = "";

    [ObservableProperty]
    private int? cuotas = 1;

    [ObservableProperty]
    private DateTime? fecha;

    // ---------- Más datos del cheque ----------

    [ObservableProperty]
    private bool masDatos;

    [ObservableProperty]
    private string sucursal = "";

    [ObservableProperty]
    private DateTime? fechaClearing;

    [ObservableProperty]
    private bool delCliente = true;

    [ObservableProperty]
    private bool electronico;

    [ObservableProperty]
    private string codigoElectronico = "";

    [ObservableProperty]
    private bool noALaOrden;

    [ObservableProperty]
    private bool cruzado;

    [ObservableProperty]
    private string cuit = "";

    [ObservableProperty]
    private string numeroCuenta = "";

    [ObservableProperty]
    private string titular = "";

    public NuevoPagoDto ADto() => Medio switch
    {
        MedioPago.Dolares => new(Medio.ToString(), Importe, MontoDolares: Monto, Cotizacion: Cotizacion),
        MedioPago.Tarjeta => new(Medio.ToString(), Importe, Detalle, Numero, Cuotas),
        MedioPago.Cheque => new(Medio.ToString(), Importe, Detalle, Numero, Fecha: Dia(Fecha),
            Cheque: new DatosChequeDto(Sucursal, Dia(FechaClearing), DelCliente, Electronico, CodigoElectronico, NoALaOrden, Cruzado, Cuit, NumeroCuenta, Titular)),
        MedioPago.Efectivo => new(Medio.ToString(), Importe),
        _ => new(Medio.ToString(), Importe, Detalle, Numero, Fecha: Dia(Fecha)),
    };

    private static DateOnly? Dia(DateTime? fecha) => fecha is { } f ? DateOnly.FromDateTime(f) : null;
}

/// <summary>
/// "Movimientos de caja": con qué se paga. Lo comparten el cobro de una factura y la cobranza de cuenta corriente.
/// Enter en un monto vacío carga lo que falta; con "+" se agrega otra tarjeta, transferencia, cheque o retención.
/// </summary>
public sealed partial class MediosPagoViewModel : ObservableObject
{
    private readonly bool retenciones;

    public MediosPagoViewModel(bool retenciones = false)
    {
        this.retenciones = retenciones;
        Reiniciar(0, null);
    }

    /// <summary>Tarjetas y planes que se ofrecen; se puede escribir otro.</summary>
    public static IReadOnlyList<string> PlanesTarjeta { get; } = ["Mercado Pago débito", "Mercado Pago crédito"];

    public static IReadOnlyList<string> Impuestos { get; } = ["IVA", "Ganancias", "Ingresos Brutos", "SUSS"];

    /// <summary>Las cuentas propias en pesos, para elegir dónde entró una transferencia.</summary>
    [ObservableProperty]
    private IReadOnlyList<string> cuentas = [];

    [ObservableProperty]
    private IReadOnlyList<string> bancos = [];

    /// <summary>Trae las cuentas y los bancos que se ofrecen. Sin ellos igual se puede escribir.</summary>
    public async Task CargarOpcionesAsync(IApiFondos api)
    {
        Cuentas = (await api.CuentasBancariasAsync()).Valor?.Where(c => c.Moneda == "Pesos").Select(c => c.Nombre).ToList() ?? [];
        Bancos = (await api.BancosAsync()).Valor?.Select(b => b.Nombre).ToList() ?? [];
    }

    public ObservableCollection<RenglonMedio> Renglones { get; } = [];

    /// <summary>Lo que hay que juntar. Negativo en una devolución.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Diferencia))]
    private decimal total;

    public decimal Cargado => Renglones.Sum(r => r.Importe);

    public decimal Diferencia => Total - Cargado;

    /// <summary>Enter en un monto cuando ya está todo asignado.</summary>
    public event Action? Completo;

    /// <summary>Vacía todo y arranca con un renglón de cada medio.</summary>
    public void Reiniciar(decimal total, decimal? cotizacion)
    {
        foreach (var r in Renglones)
        {
            r.PropertyChanged -= AlCambiar;
        }

        Renglones.Clear();
        MedioPago[] medios = [MedioPago.Efectivo, MedioPago.Dolares, MedioPago.Tarjeta, MedioPago.Transferencia, MedioPago.Cheque];
        foreach (var medio in retenciones ? [.. medios, MedioPago.Retencion] : medios)
        {
            Insertar(Renglones.Count, new RenglonMedio(medio) { Cotizacion = medio == MedioPago.Dolares ? cotizacion : null });
        }

        Total = total;
        Avisar();
    }

    /// <summary>El primer renglón de un medio.</summary>
    public RenglonMedio Primero(MedioPago medio) => Renglones.First(r => r.Medio == medio);

    [RelayCommand]
    public void Agregar(RenglonMedio renglon) => Insertar(Renglones.IndexOf(renglon) + 1, new RenglonMedio(renglon.Medio));

    /// <summary>El segundo Enter: con el monto vacío carga lo que falta; con todo asignado, cierra.</summary>
    /// <returns>false si no hizo nada (sigue al campo que viene).</returns>
    public bool Enter(RenglonMedio renglon)
    {
        if (renglon.Monto is null or 0)
        {
            Completar(renglon);
            return true;
        }

        if (Diferencia == 0)
        {
            Completo?.Invoke();
            return true;
        }

        return false;
    }

    public void Completar(RenglonMedio renglon)
    {
        if (Diferencia == 0)
        {
            return;
        }

        if (!renglon.EsDolares)
        {
            renglon.Monto = Diferencia;
        }
        else if (renglon.Cotizacion is > 0)
        {
            renglon.Monto = Math.Round(Diferencia / renglon.Cotizacion.Value, 2, MidpointRounding.AwayFromZero);
        }
    }

    public IReadOnlyList<NuevoPagoDto> Pagos() => Renglones.Where(r => r.Monto is not (null or 0)).Select(r => r.ADto()).ToList();

    private void Insertar(int indice, RenglonMedio renglon)
    {
        renglon.PropertyChanged += AlCambiar;
        Renglones.Insert(indice, renglon);
    }

    private void AlCambiar(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(RenglonMedio.Importe))
        {
            Avisar();
        }
    }

    private void Avisar()
    {
        OnPropertyChanged(nameof(Cargado));
        OnPropertyChanged(nameof(Diferencia));
    }
}
