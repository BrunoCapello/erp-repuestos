using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Tesoreria;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Movimientos de la cuenta corriente: debe, haber y saldo entre dos fechas.</summary>
public sealed partial class MovimientosCuentaViewModel : PestanaViewModel, IExportable, IDependeDelModo
{
    private readonly ICuentas cuentas;

    public MovimientosCuentaViewModel(ICuentas cuentas)
        : base(cuentas.Textos.Movimientos, "")
    {
        this.cuentas = cuentas;
        Buscador = new BuscadorCuentaViewModel(cuentas);
        Buscador.Cambio += _ => ActualizarAsync();
    }

    public BuscadorCuentaViewModel Buscador { get; }

    public string Rotulo => cuentas.Textos.Titular;

    [ObservableProperty]
    private DateTime? desde = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(-2);

    [ObservableProperty]
    private DateTime? hasta = DateTime.Today;

    [ObservableProperty]
    private bool muestraSaldoInicial = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Filas))]
    private MovimientosCuentaDto? resultado;

    [ObservableProperty]
    private string? error;

    /// <summary>Con el saldo inicial como primer renglón, si se pide.</summary>
    public IReadOnlyList<MovimientoCuentaDto> Filas => Resultado is not { } r ? []
        : MuestraSaldoInicial && Desde is { } d
            ? [new MovimientoCuentaDto(DateOnly.FromDateTime(d), default, "Saldo al inicio", "", "Pesos", null, 0, 0, r.SaldoInicial), .. r.Movimientos]
            : r.Movimientos;

    partial void OnMuestraSaldoInicialChanged(bool value) => OnPropertyChanged(nameof(Filas));

    [RelayCommand]
    public async Task ActualizarAsync()
    {
        Error = null;
        if (Buscador.Elegida is not { } elegida)
        {
            return;
        }

        var r = await cuentas.MovimientosAsync(elegida.Id, Desde is { } d ? DateOnly.FromDateTime(d) : null, Hasta is { } h ? DateOnly.FromDateTime(h) : null);
        Error = r.Error;
        Resultado = r.Valor;
    }

    public TablaExportable? Exportar() => Resultado is null ? null : new TablaExportable($"Movimientos {Buscador.Elegida?.RazonSocial}",
        ["Fecha", "Movimiento", "Comprobante", "Moneda", "Cotización", "Debe", "Haber", "Saldo"],
        Filas.Select(f => new object?[] { f.Fecha, f.Movimiento, f.Comprobante, f.Moneda, f.Cotizacion, f.Debe, f.Haber, f.Saldo }).ToList());
}
