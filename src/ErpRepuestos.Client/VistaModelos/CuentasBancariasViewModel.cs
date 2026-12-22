using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Tesoreria;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Las cuentas propias (bancos y billeteras) y sus chequeras.</summary>
public sealed partial class CuentasBancariasViewModel(IApiFondos api) : PestanaViewModel(Titulos.CuentasBancarias, "")
{
    public static IReadOnlyList<OpcionTexto> Monedas { get; } = [new("Pesos", "Pesos"), new("Dolares", "Dólares")];

    [ObservableProperty]
    private bool muestraInactivas;

    partial void OnMuestraInactivasChanged(bool value) => _ = IniciarAsync();

    [ObservableProperty]
    private IReadOnlyList<string> bancos = [];

    public async Task IniciarAsync()
    {
        Bancos = (await api.BancosAsync()).Valor?.Select(b => b.Nombre).ToList() ?? [];
        await CargarAsync(CuentaElegida?.Id, ChequeraElegida?.Id);
    }

    private async Task CargarAsync(Guid? cuenta, Guid? chequera)
    {
        var r = await api.CuentasBancariasAsync(MuestraInactivas);
        ErrorCuenta = r.Error;
        Cuentas = r.Valor ?? [];
        CuentaElegida = Cuentas.FirstOrDefault(c => c.Id == cuenta);
        OnPropertyChanged(nameof(CuentasConCheques));
        Chequeras = (await api.ChequerasAsync(MuestraInactivas)).Valor ?? [];
        ChequeraElegida = Chequeras.FirstOrDefault(c => c.Id == chequera);
    }

    // ---------- Cuenta ----------

    [ObservableProperty]
    private IReadOnlyList<CuentaBancariaDto> cuentas = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TituloCuenta))]
    private CuentaBancariaDto? cuentaElegida;

    public string TituloCuenta => CuentaElegida is null ? "Cuenta nueva" : "Modificar cuenta";

    [ObservableProperty]
    private string banco = "";

    [ObservableProperty]
    private string sucursal = "";

    [ObservableProperty]
    private string numeroCuenta = "";

    [ObservableProperty]
    private string nombre = "";

    [ObservableProperty]
    private string cbu = "";

    [ObservableProperty]
    private OpcionTexto moneda = Monedas[0];

    [ObservableProperty]
    private string cuentaContable = "";

    [ObservableProperty]
    private bool emiteCheques;

    [ObservableProperty]
    private bool cuentaActiva = true;

    [ObservableProperty]
    private string? errorCuenta;

    partial void OnCuentaElegidaChanged(CuentaBancariaDto? value)
    {
        ErrorCuenta = null;
        (Banco, Sucursal, NumeroCuenta, Nombre, Cbu) = (value?.Banco ?? "", value?.Sucursal ?? "", value?.Numero ?? "", value?.Nombre ?? "", value?.Cbu ?? "");
        (CuentaContable, EmiteCheques, CuentaActiva) = (value?.CuentaContable ?? "", value?.EmiteCheques ?? false, value?.Activa ?? true);
        Moneda = Monedas.First(m => m.Valor == (value?.Moneda ?? "Pesos"));
    }

    [RelayCommand]
    public void NuevaCuenta()
    {
        CuentaElegida = null;
        OnCuentaElegidaChanged(null);
    }

    [RelayCommand]
    public async Task GuardarCuentaAsync()
    {
        var r = await api.GuardarCuentaBancariaAsync(CuentaElegida?.Id,
            new GuardarCuentaBancariaDto(Nombre, Banco, Sucursal, NumeroCuenta, Cbu, Moneda.Valor, CuentaContable, EmiteCheques, CuentaActiva));
        ErrorCuenta = r.Error;
        if (r.Correcto)
        {
            await CargarAsync(r.Valor!.Id, ChequeraElegida?.Id);
        }
    }

    // ---------- Chequera ----------

    public IReadOnlyList<CuentaBancariaDto> CuentasConCheques => Cuentas.Where(c => c.EmiteCheques).ToList();

    [ObservableProperty]
    private IReadOnlyList<ChequeraDto> chequeras = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TituloChequera))]
    private ChequeraDto? chequeraElegida;

    public string TituloChequera => ChequeraElegida is null ? "Chequera nueva" : "Modificar chequera";

    [ObservableProperty]
    private CuentaBancariaDto? cuentaChequera;

    [ObservableProperty]
    private string numeroChequera = "";

    [ObservableProperty]
    private long? desde;

    [ObservableProperty]
    private long? hasta;

    [ObservableProperty]
    private bool electronica;

    [ObservableProperty]
    private bool chequeraActiva = true;

    [ObservableProperty]
    private string? errorChequera;

    partial void OnChequeraElegidaChanged(ChequeraDto? value)
    {
        ErrorChequera = null;
        CuentaChequera = CuentasConCheques.FirstOrDefault(c => value is null || c.Id == value.CuentaId);
        (NumeroChequera, Desde, Hasta) = (value?.Numero ?? "", value?.Desde, value?.Hasta);
        (Electronica, ChequeraActiva) = (value?.Electronica ?? false, value?.Activa ?? true);
    }

    [RelayCommand]
    public void NuevaChequera()
    {
        ChequeraElegida = null;
        OnChequeraElegidaChanged(null);
    }

    [RelayCommand]
    public async Task GuardarChequeraAsync()
    {
        if (CuentaChequera is null || Desde is null || Hasta is null)
        {
            ErrorChequera = "Cargá la cuenta y el rango de números.";
            return;
        }

        var r = await api.GuardarChequeraAsync(ChequeraElegida?.Id, new GuardarChequeraDto(CuentaChequera.Id, NumeroChequera, Desde.Value, Hasta.Value, Electronica, ChequeraActiva));
        ErrorChequera = r.Error;
        if (r.Correcto)
        {
            await CargarAsync(CuentaElegida?.Id, r.Valor!.Id);
        }
    }
}
