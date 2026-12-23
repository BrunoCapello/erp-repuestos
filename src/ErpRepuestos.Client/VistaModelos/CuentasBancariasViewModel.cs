using CommunityToolkit.Mvvm.ComponentModel;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Tesoreria;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Las cuentas propias, en bancos y billeteras.</summary>
public sealed partial class CuentasViewModel(IApiFondos api) : ListaAbmViewModel<CuentaBancariaDto>("Cuentas bancarias", "")
{
    public static IReadOnlyList<OpcionTexto> Monedas { get; } = [new("Pesos", "Pesos"), new("Dolares", "Dólares")];

    [ObservableProperty]
    private IReadOnlyList<string> bancos = [];

    [ObservableProperty]
    private string banco = "";

    [ObservableProperty]
    private string sucursal = "";

    [ObservableProperty]
    private string numero = "";

    [ObservableProperty]
    private string nombre = "";

    [ObservableProperty]
    private string cbu = "";

    [ObservableProperty]
    private OpcionTexto? moneda = Monedas[0];

    [ObservableProperty]
    private string cuentaContable = "";

    [ObservableProperty]
    private bool emiteCheques;

    /// <summary>Se guardó, se eliminó o se reactivó una cuenta: las chequeras las usan para elegir.</summary>
    public event Action? Cambiaron;

    protected override object Datos => Ficha(activa: Seleccionado?.Activa ?? true);

    private GuardarCuentaBancariaDto Ficha(bool activa) =>
        new(Nombre ?? "", Banco ?? "", Sucursal ?? "", Numero ?? "", Cbu ?? "", (Moneda ?? Monedas[0]).Valor, CuentaContable ?? "", EmiteCheques, activa);

    public override string TituloFicha => EsNuevo ? "Cuenta nueva" : Seleccionado?.Nombre ?? "Ficha de la cuenta";

    public override string TextoNuevo => "Nueva cuenta";

    public override string AyudaBusqueda => "Buscar por nombre, banco o número";

    protected override Guid IdDe(CuentaBancariaDto item) => item.Id;

    protected override bool EstaActivo(CuentaBancariaDto item) => item.Activa;

    protected override IEnumerable<string?> Textos(CuentaBancariaDto item) => [item.Nombre, item.Banco, item.Numero, item.Cbu];

    protected override async Task<ResultadoApi<IReadOnlyList<CuentaBancariaDto>>> PedirAsync()
    {
        Bancos = (await api.BancosAsync()).Valor?.Select(b => b.Nombre).ToList() ?? Bancos;
        return await api.CuentasBancariasAsync(inactivas: true);
    }

    protected override void Restaurar()
    {
        var c = Seleccionado;
        (Banco, Sucursal, Numero, Nombre, Cbu) = (c?.Banco ?? "", c?.Sucursal ?? "", c?.Numero ?? "", c?.Nombre ?? "", c?.Cbu ?? "");
        (CuentaContable, EmiteCheques) = (c?.CuentaContable ?? "", c?.EmiteCheques ?? false);
        Moneda = Monedas.First(m => m.Valor == (c?.Moneda ?? "Pesos"));
    }

    protected override async Task<Enviado> EnviarAsync() => Avisando(
        await api.GuardarCuentaBancariaAsync(EsNuevo ? null : Seleccionado!.Id, (GuardarCuentaBancariaDto)Datos), "Cuenta guardada.");

    protected override async Task<Enviado> CambiarActivoAsync(bool activo) => Avisando(
        await api.GuardarCuentaBancariaAsync(Seleccionado!.Id, Ficha(activo)), activo ? "Cuenta reactivada." : "Cuenta eliminada.");

    private Enviado Avisando(ResultadoApi<CuentaBancariaDto> r, string mensaje)
    {
        if (r.Correcto)
        {
            Cambiaron?.Invoke();
        }

        return Listo(r, mensaje);
    }
}

/// <summary>Las chequeras de las cuentas que emiten cheques.</summary>
public sealed partial class ChequerasViewModel(IApiFondos api) : ListaAbmViewModel<ChequeraDto>("Chequeras", "")
{
    [ObservableProperty]
    private IReadOnlyList<CuentaBancariaDto> cuentas = [];

    [ObservableProperty]
    private CuentaBancariaDto? cuenta;

    [ObservableProperty]
    private string numero = "";

    [ObservableProperty]
    private long? desde;

    [ObservableProperty]
    private long? hasta;

    [ObservableProperty]
    private bool electronica;

    protected override object Datos => new { Cuenta = Cuenta?.Id, Numero, Desde, Hasta, Electronica };

    private GuardarChequeraDto Ficha(bool activa) => new(Cuenta!.Id, Numero ?? "", Desde!.Value, Hasta!.Value, Electronica, activa);

    public override string TituloFicha => EsNuevo ? "Chequera nueva" : Seleccionado is { } c ? $"Chequera {c.Numero}" : "Ficha de la chequera";

    public override string TextoNuevo => "Nueva chequera";

    public override string AyudaBusqueda => "Buscar por número o cuenta";

    protected override Guid IdDe(ChequeraDto item) => item.Id;

    protected override bool EstaActivo(ChequeraDto item) => item.Activa;

    protected override IEnumerable<string?> Textos(ChequeraDto item) => [item.Numero, item.Cuenta];

    protected override async Task<ResultadoApi<IReadOnlyList<ChequeraDto>>> PedirAsync()
    {
        Cuentas = (await api.CuentasBancariasAsync(inactivas: true)).Valor?.Where(c => c.EmiteCheques).ToList() ?? Cuentas;
        return await api.ChequerasAsync(inactivas: true);
    }

    protected override void Restaurar()
    {
        var c = Seleccionado;
        Cuenta = c is null ? Cuentas.FirstOrDefault(x => x.Activa) : Cuentas.FirstOrDefault(x => x.Id == c.CuentaId);
        (Numero, Desde, Hasta, Electronica) = (c?.Numero ?? "", c?.Desde, c?.Hasta, c?.Electronica ?? false);
    }

    protected override string? Revisar() => Cuenta is null || Desde is null || Hasta is null ? "Cargá la cuenta y el rango de números." : null;

    protected override async Task<Enviado> EnviarAsync() => Listo(
        await api.GuardarChequeraAsync(EsNuevo ? null : Seleccionado!.Id, Ficha(Seleccionado?.Activa ?? true)), "Chequera guardada.");

    protected override async Task<Enviado> CambiarActivoAsync(bool activo) => Revisar() is { } falta ? new(falta) : Listo(
        await api.GuardarChequeraAsync(Seleccionado!.Id, Ficha(activo)), activo ? "Chequera reactivada." : "Chequera eliminada.");
}

/// <summary>Las cuentas propias y sus chequeras, una solapa para cada una.</summary>
public sealed class CuentasBancariasViewModel : PestanaViewModel
{
    public CuentasBancariasViewModel(IApiFondos api)
        : base(Titulos.CuentasBancarias, "")
    {
        (Cuentas, Chequeras) = (new(api), new(api));
        Cuentas.Cambiaron += () =>
        {
            if (Chequeras.SinCambios)
            {
                _ = Chequeras.ActualizarAsync();
            }
        };
    }

    public CuentasViewModel Cuentas { get; }

    public ChequerasViewModel Chequeras { get; }

    public Task IniciarAsync() => Task.WhenAll(Cuentas.IniciarAsync(), Chequeras.IniciarAsync());
}
