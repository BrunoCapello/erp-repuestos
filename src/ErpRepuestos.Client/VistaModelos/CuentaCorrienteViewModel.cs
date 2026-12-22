using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Tesoreria;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Un comprobante de la cuenta, con lo que se le va a pagar.</summary>
public sealed partial class RenglonDeuda(PartidaDto dato) : ObservableObject
{
    public PartidaDto Dato { get; } = dato;

    [ObservableProperty]
    private decimal? pago;

    [ObservableProperty]
    private decimal? descuento;

    public bool SePaga => !Dato.Informativo && Dato.Deuda != 0;

    /// <summary>Solo se descuenta de lo que se debe.</summary>
    public bool AdmiteDescuento => SePaga && Dato.Deuda > 0;

    public bool Vencido => Dato is { DiasVencido: > 0, Deuda: > 0 };

    public string TextoDias => Dato.DiasVencido is not { } d || Dato.Deuda <= 0 ? "" : d > 0 ? $"{d} vencido" : d == 0 ? "Vence hoy" : $"en {-d}";

    /// <summary>Todo lo que debe, menos el descuento.</summary>
    public void PagarTodo() => Pago = Dato.Deuda - (Descuento ?? 0);
}

/// <summary>
/// Cuenta corriente con cobranza, como en el sistema anterior: se elige el cliente (o el proveedor), se carga cuánto se paga de
/// cada comprobante (Enter en Pago vacío: todo) y el botón Cobro abre los medios de pago.
/// </summary>
public sealed partial class CuentaCorrienteViewModel : PestanaViewModel, IExportable, IDependeDelModo
{
    private readonly ICuentas cuentas;
    private readonly Func<Task<decimal?>> cotizacion;

    /// <param name="cotizacion">La del dólar vigente, para cobrar en dólares.</param>
    public CuentaCorrienteViewModel(ICuentas cuentas, Func<Task<decimal?>> cotizacion, bool puedeCobrar)
        : base(cuentas.Textos.Cuenta, "")
    {
        this.cuentas = cuentas;
        this.cotizacion = cotizacion;
        PuedeCobrar = puedeCobrar;
        Medios = new MediosPagoViewModel(retenciones: true, aProveedor: Textos.DeProveedores);
        Buscador = new BuscadorCuentaViewModel(cuentas);
        Buscador.Cambio += async _ =>
        {
            Mensaje = null;
            await ActualizarAsync();
            FocoPedido?.Invoke("Pago", Renglones.FirstOrDefault(r => r.SePaga));
        };
        Medios.Completo += () => ConfirmarCobroCommand.Execute(null);
    }

    /// <summary>"Pago" (con su renglón) o "Cobro".</summary>
    public event Action<string, RenglonDeuda?>? FocoPedido;

    /// <summary>Botón "Movimientos": la ventana abre esa pantalla con este cliente.</summary>
    public event Action<CuentaElegida>? MovimientosPedidos;

    public bool PuedeCobrar { get; }

    public TextosCuentas Textos => cuentas.Textos;

    public string TextoConfirmar => $"Confirmar {Textos.Boton.ToLowerInvariant()}";

    public BuscadorCuentaViewModel Buscador { get; }

    public MediosPagoViewModel Medios { get; }

    public ObservableCollection<RenglonDeuda> Renglones { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoPonderado), nameof(TextoLimite), nameof(TextoDisponible))]
    [NotifyCanExecuteChangedFor(nameof(CobrarCommand), nameof(PagarTodoCommand), nameof(VerMovimientosCommand))]
    private CuentaCorrienteDto? cuenta;

    [ObservableProperty]
    private bool muestraRemitos;

    [ObservableProperty]
    private bool muestraPagados;

    /// <summary>Solo lo vencido hace esta cantidad de días o más. Vacío: todo.</summary>
    [ObservableProperty]
    private int? diasVencidos;

    [ObservableProperty]
    private DateTime? fechaPago = DateTime.Today;

    [ObservableProperty]
    private string cobrador = "";

    [ObservableProperty]
    private string observaciones = "";

    [ObservableProperty]
    private string? error;

    [ObservableProperty]
    private string? mensaje;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CobrarCommand), nameof(ConfirmarCobroCommand))]
    private bool ocupado;

    public string TextoPonderado => Cuenta?.DiasPonderados is not { } d ? "" : d < 0 ? $"{-d:0.##} días vencido" : $"{d:0.##} días a vencer";

    public string TextoLimite => Cuenta is null ? "" : Cuenta.LimiteCredito?.ToString("C2") ?? "Sin límite";

    public string TextoDisponible => Cuenta is null ? "" : Cuenta.Disponible?.ToString("C2") ?? "Sin límite";

    public decimal TotalPago => Renglones.Sum(r => r.Pago ?? 0);

    public decimal TotalDescuento => Renglones.Sum(r => r.Descuento ?? 0);

    /// <summary>Lo que baja la deuda: pago + descuento.</summary>
    public decimal TotalAplicado => TotalPago + TotalDescuento;

    // ---------- La cuenta ----------

    [RelayCommand]
    public async Task ActualizarAsync()
    {
        Error = null;
        if (Buscador.Elegida is not { } elegida)
        {
            return;
        }

        var r = await cuentas.CuentaAsync(elegida.Id, MuestraRemitos, MuestraPagados);
        if (!r.Correcto)
        {
            Error = r.Error;
            return;
        }

        foreach (var viejo in Renglones)
        {
            viejo.PropertyChanged -= AlCambiarRenglon;
        }

        Renglones.Clear();
        Cuenta = r.Valor;
        foreach (var p in r.Valor!.Partidas.Where(p => DiasVencidos is not { } d || p.DiasVencido >= d))
        {
            var renglon = new RenglonDeuda(p);
            renglon.PropertyChanged += AlCambiarRenglon;
            Renglones.Add(renglon);
        }

        AvisarTotales();
    }

    partial void OnMuestraRemitosChanged(bool value) => ActualizarCommand.Execute(null);

    partial void OnMuestraPagadosChanged(bool value) => ActualizarCommand.Execute(null);

    partial void OnDiasVencidosChanged(int? value) => ActualizarCommand.Execute(null);

    private void AlCambiarRenglon(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(RenglonDeuda.Pago) or nameof(RenglonDeuda.Descuento))
        {
            AvisarTotales();
        }
    }

    private void AvisarTotales()
    {
        OnPropertyChanged(nameof(TotalPago));
        OnPropertyChanged(nameof(TotalDescuento));
        OnPropertyChanged(nameof(TotalAplicado));
    }

    /// <summary>Enter en Pago: vacío, carga todo lo que debe; con importe, pasa al comprobante que sigue.</summary>
    public void EnterEnPago(RenglonDeuda renglon)
    {
        if (renglon.Pago is null or 0)
        {
            renglon.PagarTodo();
            FocoPedido?.Invoke("Pago", renglon);
            return;
        }

        var siguiente = Renglones.Skip(Renglones.IndexOf(renglon) + 1).FirstOrDefault(r => r.SePaga);
        FocoPedido?.Invoke("Pago", siguiente ?? renglon);
    }

    private bool HayCuenta() => Cuenta is not null;

    /// <summary>Paga todo lo que debe y usa todos los créditos.</summary>
    [RelayCommand(CanExecute = nameof(HayCuenta))]
    public void PagarTodo()
    {
        foreach (var r in Renglones.Where(r => r.SePaga))
        {
            r.PagarTodo();
        }
    }

    [RelayCommand(CanExecute = nameof(HayCuenta))]
    public void VerMovimientos() => MovimientosPedidos?.Invoke(Buscador.Elegida!);

    // ---------- Cobro ----------

    [ObservableProperty]
    private bool mostrarCobro;

    private bool PuedeAbrirCobro() => PuedeCobrar && !Ocupado && Cuenta is not null;

    /// <summary>Botón Cobro (o F12): abre los medios de pago con el total. Sin nada marcado, es un pago a cuenta.</summary>
    [RelayCommand(CanExecute = nameof(PuedeAbrirCobro))]
    public async Task CobrarAsync()
    {
        Error = Mensaje = null;
        var malo = Renglones.FirstOrDefault(r => Math.Abs((r.Pago ?? 0) + (r.Descuento ?? 0)) > Math.Abs(r.Dato.Deuda) + 0.009m
            || ((r.Pago ?? 0) != 0 && Math.Sign(r.Pago!.Value) != Math.Sign(r.Dato.Deuda)));
        if (malo is not null)
        {
            Error = malo.Dato.Deuda < 0
                ? $"{malo.Dato.Tipo} {malo.Dato.Numero} es un crédito: va en negativo y hasta {malo.Dato.Deuda:C2}."
                : $"{malo.Dato.Tipo} {malo.Dato.Numero}: el pago y el descuento no pueden superar lo que debe ({malo.Dato.Deuda:C2}).";
            FocoPedido?.Invoke("Pago", malo);
            return;
        }

        if (TotalPago < 0)
        {
            Error = "Los créditos usados superan lo que se paga.";
            return;
        }

        await Medios.RefrescarAsync();
        Medios.Reiniciar(TotalPago, await cotizacion());
        MostrarCobro = true;
        FocoPedido?.Invoke("Cobro", null);
    }

    /// <summary>Abre los medios de pago para un comprobante recién cargado (una factura de contado).</summary>
    public async Task PagarComprobanteAsync(CuentaElegida titular, Guid comprobante)
    {
        await Buscador.ElegirAsync(titular);
        if (Renglones.FirstOrDefault(r => r.Dato.Id == comprobante) is { SePaga: true } renglon)
        {
            renglon.PagarTodo();
            await CobrarAsync();
        }
    }

    [RelayCommand]
    public void CancelarCobro()
    {
        MostrarCobro = false;
        Error = null;
    }

    private bool PuedeConfirmar() => !Ocupado;

    [RelayCommand(CanExecute = nameof(PuedeConfirmar))]
    public async Task ConfirmarCobroAsync()
    {
        Error = null;
        if (Medios.Diferencia > 0.009m)
        {
            Error = $"Falta asignar {Medios.Diferencia:C2}. Enter en un monto vacío carga lo que falta.";
            return;
        }

        Ocupado = true;
        try
        {
            var r = await cuentas.RegistrarAsync(new NuevoReciboDto(
                Buscador.Elegida!.Id,
                Renglones.Where(x => x.Pago is not (null or 0) || x.Descuento is not (null or 0))
                    .Select(x => new AplicacionDto(x.Dato.Origen, x.Dato.Id, x.Pago ?? 0, x.Descuento ?? 0)).ToList(),
                Medios.Pagos(),
                FechaPago is { } f ? DateOnly.FromDateTime(f) : null,
                Cobrador, Observaciones));
            if (!r.Correcto)
            {
                Error = r.Error;
                return;
            }

            MostrarCobro = false;
            Observaciones = "";
            await ActualizarAsync();
            Mensaje = $"{r.Valor!.NumeroCompleto} grabado por {r.Valor.Total:C2}." + (r.Valor.ACuenta > 0 ? $" Quedan {r.Valor.ACuenta:C2} a cuenta." : "");
            PedirImpresion(Textos.DeProveedores ? ClaseImpreso.Pago : ClaseImpreso.Recibo, r.Valor.Id);
        }
        finally
        {
            Ocupado = false;
        }
    }

    public TablaExportable? Exportar() => Cuenta is null ? null : new TablaExportable($"Cuenta corriente {Cuenta.RazonSocial}",
        ["Tipo", "Número", "Fecha", "Vencimiento", "Días vencido", "Total", "Pagado", "Deuda"],
        Renglones.Select(r => new object?[] { r.Dato.Nombre, r.Dato.Numero, r.Dato.Fecha, r.Dato.Vencimiento, r.Dato.DiasVencido, r.Dato.Total, r.Dato.Pagado, r.Dato.Deuda }).ToList());
}
