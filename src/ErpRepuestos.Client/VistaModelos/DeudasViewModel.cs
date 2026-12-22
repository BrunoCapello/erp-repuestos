using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Tesoreria;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Deudas totales: todos los que tienen saldo, separado por cuánto hace que venció.</summary>
public sealed partial class DeudasViewModel(ICuentas cuentas) : PestanaViewModel(Titulos.DeudasClientes, ""), IExportable, IDependeDelModo
{
    /// <summary>Doble clic: la ventana abre la cuenta corriente de ese cliente.</summary>
    public event Action<CuentaElegida>? CuentaPedida;

    [ObservableProperty]
    private string texto = "";

    [ObservableProperty]
    private bool soloVencidas;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TotalSaldo), nameof(TotalVencido), nameof(TotalPorVencer), nameof(TotalAFavor))]
    private IReadOnlyList<DeudaDto> filas = [];

    [ObservableProperty]
    private DeudaDto? seleccionada;

    [ObservableProperty]
    private string? error;

    public decimal TotalSaldo => Filas.Sum(f => f.Saldo);

    public decimal TotalPorVencer => Filas.Sum(f => f.PorVencer);

    public decimal TotalVencido => Filas.Sum(f => f.Hasta30 + f.Hasta60 + f.Hasta90 + f.Mas90);

    public decimal TotalAFavor => Filas.Sum(f => f.AFavor);

    partial void OnSoloVencidasChanged(bool value) => BuscarCommand.Execute(null);

    [RelayCommand]
    public async Task BuscarAsync()
    {
        var r = await cuentas.DeudasAsync(Texto, SoloVencidas);
        Error = r.Error;
        Filas = r.Valor ?? [];
    }

    public void AbrirCuenta()
    {
        if (Seleccionada is { } d)
        {
            CuentaPedida?.Invoke(new CuentaElegida(d.TitularId, d.Codigo, d.RazonSocial, null));
        }
    }

    public TablaExportable Exportar() => new(Titulo,
        ["Código", "Razón social", "Teléfono", "Vendedor", "Por vencer", "1 a 30", "31 a 60", "61 a 90", "Más de 90", "A favor", "Saldo", "Último cobro"],
        Filas.Select(f => new object?[] { f.Codigo, f.RazonSocial, f.Telefono, f.Vendedor, f.PorVencer, f.Hasta30, f.Hasta60, f.Hasta90, f.Mas90, f.AFavor, f.Saldo, f.UltimoCobro }).ToList());

    TablaExportable? IExportable.Exportar() => Exportar();
}
