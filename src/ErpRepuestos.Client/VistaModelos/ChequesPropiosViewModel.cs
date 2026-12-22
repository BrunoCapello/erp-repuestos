using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Tesoreria;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Planilla de cheques propios: los pendientes de cobro y los históricos (ya debitados).</summary>
public sealed partial class ChequesPropiosViewModel(IApiFondos api) : PestanaViewModel(Titulos.ChequesPropios, ""), IExportable, IDependeDelModo
{
    public static IReadOnlyList<OpcionTexto> Fechas { get; } = [new("Egreso", "Fecha egreso"), new("Cheque", "Fecha cheque")];

    [ObservableProperty]
    private int solapa;

    [ObservableProperty]
    private long? numeroDesde;

    [ObservableProperty]
    private long? numeroHasta;

    [ObservableProperty]
    private IReadOnlyList<CuentaBancariaDto> cuentas = [];

    /// <summary>Vacía: todas.</summary>
    [ObservableProperty]
    private CuentaBancariaDto? cuentaFiltro;

    [ObservableProperty]
    private string destinatario = "";

    [ObservableProperty]
    private OpcionTexto porFecha = Fechas[0];

    [ObservableProperty]
    private DateTime? desde;

    [ObservableProperty]
    private DateTime? hasta;

    [ObservableProperty]
    private bool electronicos = true;

    [ObservableProperty]
    private bool fisicos = true;

    [ObservableProperty]
    private bool muestraRechazados;

    [ObservableProperty]
    private bool muestraAnulados;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoCantidad), nameof(Total))]
    private IReadOnlyList<ChequePropioDto> filas = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PuedeDebitar), nameof(PuedeDarDeBaja), nameof(PuedeVolver))]
    private ChequePropioDto? seleccionado;

    [ObservableProperty]
    private string? error;

    [ObservableProperty]
    private string? mensaje;

    /// <summary>Los que valen: ni rechazados ni anulados.</summary>
    public decimal Total => Filas.Where(f => f.Estado is "Pendiente" or "Debitado").Sum(f => f.Importe);

    public string TextoCantidad => $"Cheques: {Filas.Count}   Rechazados: {Filas.Count(f => f.Estado == "Rechazado")}";

    public bool PuedeDebitar => Seleccionado?.Estado == "Pendiente";

    public bool PuedeDarDeBaja => Seleccionado is { Estado: "Pendiente", DePago: false };

    public bool PuedeVolver => Seleccionado?.Estado is "Debitado" or "Rechazado";

    partial void OnSolapaChanged(int value) => BuscarCommand.Execute(null);

    partial void OnMuestraRechazadosChanged(bool value) => BuscarCommand.Execute(null);

    partial void OnMuestraAnuladosChanged(bool value) => BuscarCommand.Execute(null);

    public async Task IniciarAsync()
    {
        await BuscarAsync();
        Cuentas = (await api.CuentasBancariasAsync()).Valor?.Where(c => c.EmiteCheques).ToList() ?? [];
    }

    [RelayCommand]
    public async Task BuscarAsync()
    {
        Mensaje = null;
        var r = await api.ChequesPropiosAsync(new FiltroChequesPropiosDto(Solapa == 1, NumeroDesde, NumeroHasta, CuentaFiltro?.Id, Destinatario, PorFecha.Valor,
            Desde.ADia(), Hasta.ADia(), Electronicos == Fisicos ? null : Electronicos, MuestraRechazados, MuestraAnulados));
        Error = r.Error;
        Filas = r.Valor ?? [];
        Seleccionado = Filas.FirstOrDefault();
    }

    [RelayCommand]
    public void TodasLasCuentas() => CuentaFiltro = null;

    // ---------- Formularios ----------

    /// <summary>"Nuevo", "Debito", "Baja" o null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EnNuevo), nameof(EnDebito), nameof(EnBaja))]
    private string? formulario;

    public bool EnNuevo => Formulario == "Nuevo";

    public bool EnDebito => Formulario == "Debito";

    public bool EnBaja => Formulario == "Baja";

    [ObservableProperty]
    private string? errorFormulario;

    [ObservableProperty]
    private CuentaBancariaDto? cuenta;

    [ObservableProperty]
    private long? numero;

    [ObservableProperty]
    private decimal? importe;

    [ObservableProperty]
    private DateTime? fechaCheque = DateTime.Today;

    [ObservableProperty]
    private string aNombreDe = "";

    [ObservableProperty]
    private bool electronico;

    [ObservableProperty]
    private string observaciones = "";

    [ObservableProperty]
    private DateTime? fechaDebito = DateTime.Today;

    [ObservableProperty]
    private bool esRechazo;

    [ObservableProperty]
    private string motivo = "";

    [RelayCommand]
    public void Cancelar() => Formulario = null;

    [RelayCommand]
    public async Task NuevoAsync()
    {
        (ErrorFormulario, Mensaje) = (null, null);
        (Importe, FechaCheque, ANombreDe, Observaciones) = (null, DateTime.Today, "", "");
        var primera = Cuenta ?? (Cuentas.Count > 0 ? Cuentas[0] : null);
        Cuenta = null;
        Cuenta = primera;
        await SugerirNumeroAsync();
        Formulario = "Nuevo";
    }

    partial void OnCuentaChanged(CuentaBancariaDto? value)
    {
        if (EnNuevo)
        {
            _ = SugerirNumeroAsync();
        }
    }

    /// <summary>El que sigue en la chequera.</summary>
    private async Task SugerirNumeroAsync()
    {
        var chequera = (await api.ChequerasAsync()).Valor?.FirstOrDefault(c => c.CuentaId == Cuenta?.Id && c.Proximo is not null);
        Numero = chequera?.Proximo;
        Electronico = chequera?.Electronica ?? false;
    }

    [RelayCommand]
    public async Task EmitirAsync()
    {
        if (Cuenta is null || Numero is null || Importe is null || FechaCheque is null)
        {
            ErrorFormulario = Cuentas.Count == 0
                ? "No hay cuentas que emitan cheques. Se cargan en Bancos y cheques → Cuentas bancarias."
                : "Cargá la cuenta, el número, el importe y la fecha.";
            return;
        }

        await TerminarAsync(await api.EmitirChequeAsync(new NuevoChequePropioDto(Cuenta.Id, Numero.Value, Importe.Value, FechaCheque.ADia()!.Value, ANombreDe,
            Electronico: Electronico, Observaciones: Observaciones)), "emitido");
    }

    [RelayCommand]
    public void PedirDebito()
    {
        if (PuedeDebitar)
        {
            (ErrorFormulario, FechaDebito) = (null, DateTime.Today);
            Formulario = "Debito";
        }
    }

    [RelayCommand]
    public async Task DebitarAsync() => await TerminarAsync(await api.DebitarChequeAsync(Seleccionado!.Id, FechaDebito.ADia()), "debitado de la cuenta");

    [RelayCommand]
    public void PedirBaja(string rechazo)
    {
        if (PuedeDarDeBaja)
        {
            (ErrorFormulario, EsRechazo, Motivo) = (null, rechazo == "si", "");
            Formulario = "Baja";
        }
    }

    [RelayCommand]
    public async Task DarDeBajaAsync() =>
        await TerminarAsync(await api.BajaChequePropioAsync(Seleccionado!.Id, EsRechazo, Motivo), EsRechazo ? "rechazado" : "anulado");

    [RelayCommand]
    public async Task VolverAPendienteAsync()
    {
        if (PuedeVolver)
        {
            var r = await api.ChequePropioAPendienteAsync(Seleccionado!.Id);
            await TerminarAsync(r, "otra vez pendiente");
            Error = r.Error;
        }
    }

    private async Task TerminarAsync(ResultadoApi<ChequePropioDto> r, string que)
    {
        ErrorFormulario = r.Error;
        if (r.Correcto)
        {
            Formulario = null;
            await BuscarAsync();
            Mensaje = $"Cheque {r.Valor!.Numero} de {r.Valor.Cuenta}: {que}.";
        }
    }

    TablaExportable? IExportable.Exportar() => new(Titulo,
        ["Egreso", "Fecha cheque", "Débito", "Número", "Cuenta", "A nombre de", "Importe", "Estado", "Electrónico", "Observaciones"],
        Filas.Select(f => new object?[] { f.FechaEmision, f.FechaCheque, f.FechaDebito, f.Numero, f.Cuenta, f.Destinatario, f.Importe, f.Estado, f.Electronico ? "Sí" : "",
            f.Observaciones }).ToList());
}
