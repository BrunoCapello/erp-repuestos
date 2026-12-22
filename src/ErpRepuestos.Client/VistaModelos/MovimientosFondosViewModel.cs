using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Tesoreria;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Caja diaria o movimientos de una cuenta bancaria: lo que entró y salió, con saldo, y la carga a mano.</summary>
public sealed partial class MovimientosFondosViewModel(IApiFondos api, bool caja, bool puedeCargar)
    : PestanaViewModel(caja ? Titulos.CajaDiaria : Titulos.MovimientosBancarios, ""), IExportable, IDependeDelModo
{
    public bool EsCaja { get; } = caja;

    public bool EsBanco => !EsCaja;

    public bool PuedeCargar { get; } = puedeCargar;

    [ObservableProperty]
    private IReadOnlyList<CuentaBancariaDto> cuentas = [];

    /// <summary>La que se mira. En la caja, no se usa.</summary>
    [ObservableProperty]
    private CuentaBancariaDto? cuenta;

    [ObservableProperty]
    private DateTime? desde = caja ? DateTime.Today : DateTime.Today.AddDays(-30);

    [ObservableProperty]
    private DateTime? hasta = DateTime.Today;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Filas), nameof(Ingresos), nameof(Egresos))]
    private MovimientosFondosDto? resultado;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PuedeAnular))]
    private MovimientoFondosDto? seleccionado;

    [ObservableProperty]
    private string? error;

    [ObservableProperty]
    private string? mensaje;

    public IReadOnlyList<MovimientoFondosDto> Filas => Resultado?.Movimientos ?? [];

    public decimal Ingresos => Filas.Sum(f => f.Ingreso);

    public decimal Egresos => Filas.Sum(f => f.Egreso);

    /// <summary>Solo lo cargado a mano; lo demás se anula desde su comprobante.</summary>
    public bool PuedeAnular => PuedeCargar && Seleccionado?.Id is not null;

    partial void OnCuentaChanged(CuentaBancariaDto? value)
    {
        if (EsBanco)
        {
            BuscarCommand.Execute(null);
        }
    }

    public async Task IniciarAsync()
    {
        var r = await api.CuentasBancariasAsync();
        Error = r.Error;
        Cuentas = r.Valor ?? [];
        if (EsCaja)
        {
            await BuscarAsync();
        }
        else if (Cuentas.Count > 0)
        {
            Cuenta = Cuentas[0];
        }
        else
        {
            Error ??= "Todavía no hay cuentas. Se cargan en Bancos y cheques → Cuentas bancarias.";
        }
    }

    [RelayCommand]
    public async Task BuscarAsync()
    {
        Mensaje = null;
        if (EsBanco && Cuenta is null)
        {
            return;
        }

        var r = await api.MovimientosFondosAsync(EsCaja ? null : Cuenta!.Id, Desde.ADia(), Hasta.ADia());
        Error = r.Error;
        Resultado = r.Valor;
    }

    // ---------- Carga a mano ----------

    public IReadOnlyList<OpcionTexto> Tipos { get; } = caja
        ? [new("Egreso", "Egreso (gasto o retiro)"), new("Ingreso", "Ingreso"), new("Deposito", "Depósito en el banco"), new("Extraccion", "Extracción del banco")]
        : [new("Egreso", "Egreso (gasto o comisión)"), new("Ingreso", "Ingreso"), new("Deposito", "Depósito de efectivo"), new("Extraccion", "Extracción a la caja")];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PideCuenta), nameof(PideMoneda))]
    private OpcionTexto? tipo;

    /// <summary>Desde la caja, un pase necesita saber a qué banco.</summary>
    public bool PideCuenta => EsCaja && Tipo?.Valor is "Deposito" or "Extraccion";

    public bool PideMoneda => EsCaja && Tipo?.Valor is "Ingreso" or "Egreso";

    [ObservableProperty]
    private CuentaBancariaDto? cuentaPase;

    [ObservableProperty]
    private DateTime? fecha = DateTime.Today;

    [ObservableProperty]
    private string concepto = "";

    [ObservableProperty]
    private string detalle = "";

    [ObservableProperty]
    private decimal? importe;

    [ObservableProperty]
    private bool enDolares;

    [ObservableProperty]
    private bool mostrarCarga;

    [ObservableProperty]
    private string? errorCarga;

    [RelayCommand]
    public void Nuevo()
    {
        (Tipo, Fecha, Concepto, Detalle, Importe, EnDolares, ErrorCarga) = (Tipos[0], DateTime.Today, "", "", null, false, null);
        CuentaPase = Cuentas.Count > 0 ? Cuentas[0] : null;
        MostrarCarga = true;
    }

    [RelayCommand]
    public void Cancelar() => MostrarCarga = false;

    [RelayCommand]
    public async Task GuardarAsync()
    {
        var r = await api.CargarMovimientoAsync(new NuevoMovimientoFondosDto(Tipo!.Valor, EsBanco ? Cuenta?.Id : PideCuenta ? CuentaPase?.Id : null, Concepto, Importe ?? 0,
            Fecha.ADia(), PideMoneda && EnDolares ? "Dolares" : "Pesos", Detalle));
        ErrorCarga = r.Error;
        if (r.Correcto)
        {
            MostrarCarga = false;
            await BuscarAsync();
            Mensaje = "Movimiento cargado.";
        }
    }

    [RelayCommand]
    public async Task AnularAsync()
    {
        if (Seleccionado?.Id is not { } id)
        {
            return;
        }

        var r = await api.AnularMovimientoAsync(id);
        if (r.Correcto)
        {
            await BuscarAsync();
            Mensaje = "Movimiento anulado.";
        }
        else
        {
            Error = r.Error;
        }
    }

    TablaExportable? IExportable.Exportar() => Resultado is null ? null : new TablaExportable(EsCaja ? Titulo : $"Movimientos {Cuenta!.Nombre}",
        ["Fecha", "Concepto", "Detalle", "Titular", "Ingreso", "Egreso", "Saldo", "Dólares", "Saldo dólares"],
        Filas.Select(f => new object?[] { f.Fecha, f.Concepto, f.Detalle, f.Titular, f.Ingreso, f.Egreso, f.Saldo, f.Dolares, f.SaldoDolares }).ToList());
}
