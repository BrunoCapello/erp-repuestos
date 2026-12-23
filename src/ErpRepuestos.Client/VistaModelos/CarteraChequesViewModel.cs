using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Tesoreria;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Un cheque de la planilla, con la marca para depositarlo y la suma hasta ese renglón.</summary>
public sealed partial class FilaCheque(ChequeDto dato, decimal acumulado) : ObservableObject
{
    public ChequeDto Dato { get; } = dato;

    public decimal Acumulado { get; } = acumulado;

    [ObservableProperty]
    private bool marcado;

    public bool SePuedeMarcar => Dato.Estado == "EnCartera";

    public string Tipo => (Dato.Diferido ? "Diferido" : "Común") + (Dato.Datos.Electronico ? " · e-cheq" : "");

    public string BancoCompleto => Dato.Datos.Sucursal is null ? Dato.Banco : $"{Dato.Banco} - {Dato.Datos.Sucursal}";
}

/// <summary>
/// Planilla de cheques de terceros. Abre con los que están en cartera (o los rechazados) y desde acá se depositan, se
/// corrigen, se rechazan y se ingresan los anteriores al sistema.
/// </summary>
public sealed partial class CarteraChequesViewModel : PestanaViewModel, IExportable, IDependeDelModo
{
    private readonly IApiFondos api;
    private readonly CatalogoBancos catalogo = new();

    public CarteraChequesViewModel(IApiFondos api, ICuentas clientes, bool rechazados = false)
        : base(rechazados ? Titulos.ChequesRechazados : Titulos.CarteraCheques, "")
    {
        this.api = api;
        Buscador = new BuscadorCuentaViewModel(clientes);
        datos = new DatosChequeViewModel(catalogo);
        estado = Estados[rechazados ? 3 : 0];
        if (rechazados)
        {
            (porFecha, desde, hasta) = (Fechas[4], DateTime.Today.AddDays(-60), DateTime.Today);
        }
    }

    public static IReadOnlyList<OpcionTexto> Estados { get; } =
        [new("EnCartera", "En cartera"), new("Depositado", "Depositados"), new("Entregado", "Entregados a proveedores"), new("Rechazado", "Rechazados"), new("Anulado", "Anulados"), new("", "Todos")];

    public static IReadOnlyList<OpcionTexto> Fechas { get; } =
        [new("Cheque", "Fecha cheque"), new("Ingreso", "Fecha ingreso"), new("Clearing", "Fecha clearing"), new("Egreso", "Fecha egreso"), new("Rechazo", "Fecha rechazo")];

    // ---------- Filtros ----------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VeEgreso), nameof(VeRechazo), nameof(VeMarca))]
    private OpcionTexto estado;

    [ObservableProperty]
    private OpcionTexto porFecha = Fechas[0];

    [ObservableProperty]
    private DateTime? desde;

    [ObservableProperty]
    private DateTime? hasta;

    [ObservableProperty]
    private string numero = "";

    [ObservableProperty]
    private string numeroCuenta = "";

    [ObservableProperty]
    private string banco = "";

    [ObservableProperty]
    private string cliente = "";

    [ObservableProperty]
    private string destino = "";

    [ObservableProperty]
    private bool comunes = true;

    [ObservableProperty]
    private bool diferidos = true;

    [ObservableProperty]
    private bool electronicos = true;

    [ObservableProperty]
    private bool fisicos = true;

    public bool VeMarca => Estado.Valor == "EnCartera";

    public bool VeEgreso => Estado.Valor is "Depositado" or "Entregado" or "";

    public bool VeRechazo => Estado.Valor is "Rechazado" or "";

    partial void OnEstadoChanged(OpcionTexto value) => BuscarCommand.Execute(null);

    // ---------- Lista ----------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoCantidad), nameof(Total))]
    private IReadOnlyList<FilaCheque> filas = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PuedeModificar), nameof(PuedeRechazar), nameof(PuedeVolverACartera), nameof(PuedeDeshacerRechazo), nameof(TextoSeleccionado))]
    private FilaCheque? seleccionada;

    [ObservableProperty]
    private string? error;

    [ObservableProperty]
    private string? mensaje;

    public string TextoCantidad => $"{Filas.Count} cheque{(Filas.Count == 1 ? "" : "s")}";

    public decimal Total => Filas.Sum(f => f.Dato.Importe);

    public IReadOnlyList<FilaCheque> Marcados => Filas.Where(f => f.Marcado).ToList();

    public string TextoMarcados => Marcados is { Count: > 0 } m ? $"{m.Count} marcado{(m.Count == 1 ? "" : "s")}: {m.Sum(f => f.Dato.Importe):C2}" : "";

    public bool PuedeModificar => Seleccionada?.Dato.Estado == "EnCartera";

    public bool PuedeRechazar => Seleccionada?.Dato.Estado is "EnCartera" or "Depositado" or "Entregado";

    public bool PuedeVolverACartera => Seleccionada?.Dato.Estado == "Depositado";

    public bool PuedeDeshacerRechazo => Seleccionada?.Dato.Estado == "Rechazado";

    /// <summary>De dónde vino, a dónde fue y por qué volvió.</summary>
    public string TextoSeleccionado
    {
        get
        {
            if (Seleccionada?.Dato is not { } d)
            {
                return "";
            }

            var partes = new List<string> { d.Origen is null ? $"Ingresado el {d.FechaIngreso:dd/MM/yyyy}" : $"Entró con {d.Origen} el {d.FechaIngreso:dd/MM/yyyy}" };
            if (d.Destino is not null)
            {
                partes.Add($"salió a {d.Destino} el {d.FechaEgreso:dd/MM/yyyy}");
            }

            if (d.FechaRechazo is not null)
            {
                partes.Add($"rechazado por {d.EntidadRechazo} el {d.FechaRechazo:dd/MM/yyyy}: {d.MotivoRechazo}");
            }

            if (d.Datos.Titular is not null)
            {
                partes.Add($"firma {d.Datos.Titular}");
            }

            if (d.Observaciones is not null)
            {
                partes.Add(d.Observaciones);
            }

            return string.Join(" · ", partes);
        }
    }

    public async Task IniciarAsync()
    {
        await BuscarAsync();
        await catalogo.CargarAsync(api);
        Bancos = catalogo.Bancos.Select(b => b.Nombre).ToList();
        Cuentas = (await api.CuentasBancariasAsync()).Valor?.Where(c => c.Moneda == "Pesos").ToList() ?? [];
        CuentaDeposito = Cuentas.Count > 0 ? Cuentas[0] : null;
    }

    private int ultimaBusqueda;

    [RelayCommand]
    public async Task BuscarAsync()
    {
        Mensaje = null;
        var pedido = ++ultimaBusqueda;
        var r = await api.ChequesAsync(new FiltroChequesDto(Estado.Valor, Numero, NumeroCuenta, Banco, Cliente, Destino, PorFecha.Valor, Desde.ADia(), Hasta.ADia(),
            Uno(Diferidos, Comunes), Uno(Electronicos, Fisicos)));
        if (pedido != ultimaBusqueda)
        {
            return; // Se cambió un filtro mientras tanto: vale la búsqueda más nueva.
        }

        Error = r.Error;
        foreach (var vieja in Filas)
        {
            vieja.PropertyChanged -= AlMarcar;
        }

        var acumulado = 0m;
        var nuevas = (r.Valor ?? []).Where(_ => (Comunes || Diferidos) && (Electronicos || Fisicos)).Select(c => new FilaCheque(c, acumulado += c.Importe)).ToList();
        nuevas.ForEach(f => f.PropertyChanged += AlMarcar);
        Filas = nuevas;
        Seleccionada = nuevas.FirstOrDefault();
        AlMarcar(null, new PropertyChangedEventArgs(null));

        // Con los dos tildados (o ninguno) no hace falta filtrar.
        static bool? Uno(bool si, bool no) => si == no ? null : si;
    }

    private void AlMarcar(object? sender, PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(Marcados));
        OnPropertyChanged(nameof(TextoMarcados));
        PedirDepositoCommand.NotifyCanExecuteChanged();
    }

    // ---------- Formularios: uno abierto por vez ----------

    /// <summary>"Deposito", "Datos", "Rechazo" o null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EnDeposito), nameof(EnDatos), nameof(EnRechazo))]
    private string? formulario;

    public bool EnDeposito => Formulario == "Deposito";

    public bool EnDatos => Formulario == "Datos";

    public bool EnRechazo => Formulario == "Rechazo";

    [ObservableProperty]
    private string? errorFormulario;

    private void AbrirFormulario(string cual)
    {
        ErrorFormulario = null;
        Mensaje = null;
        Formulario = cual;
    }

    [RelayCommand]
    public void Cancelar() => Formulario = null;

    private async Task TerminarAsync<T>(ResultadoApi<T> r, Func<string> mensaje)
    {
        ErrorFormulario = r.Error;
        if (r.Correcto)
        {
            var texto = mensaje();
            Formulario = null;
            await BuscarAsync();
            Mensaje = texto;
        }
    }

    // ---------- Depósito ----------

    [ObservableProperty]
    private IReadOnlyList<CuentaBancariaDto> cuentas = [];

    [ObservableProperty]
    private CuentaBancariaDto? cuentaDeposito;

    [ObservableProperty]
    private DateTime? fechaDeposito = DateTime.Today;

    private bool HayMarcados() => Marcados.Count > 0;

    [RelayCommand(CanExecute = nameof(HayMarcados))]
    public void PedirDeposito() => AbrirFormulario("Deposito");

    [RelayCommand]
    public async Task DepositarAsync()
    {
        if (CuentaDeposito is null)
        {
            ErrorFormulario = "Elegí la cuenta. Se cargan en Bancos y cheques → Cuentas bancarias.";
            return;
        }

        var texto = TextoMarcados;
        await TerminarAsync(await api.DepositarChequesAsync(new DepositarChequesDto(Marcados.Select(f => f.Dato.Id).ToList(), CuentaDeposito.Id, FechaDeposito.ADia())),
            () => $"Depositado en {CuentaDeposito.Nombre}. {texto}.");
    }

    // ---------- Modificar o ingresar ----------

    public BuscadorCuentaViewModel Buscador { get; }

    [ObservableProperty]
    private IReadOnlyList<string> bancos = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TituloDatos))]
    private DatosChequeViewModel datos;

    public string TituloDatos => Datos.EsNuevo ? "Ingreso de cheque" : $"Modificación de cheque · {Seleccionada?.Dato.RazonSocial}";

    [RelayCommand]
    public void Nuevo()
    {
        Datos = new DatosChequeViewModel(catalogo);
        Buscador.Limpiar();
        AbrirFormulario("Datos");
    }

    [RelayCommand]
    public void Modificar()
    {
        if (PuedeModificar)
        {
            Datos = new DatosChequeViewModel(catalogo, Seleccionada!.Dato);
            AbrirFormulario("Datos");
        }
    }

    [RelayCommand]
    public async Task GuardarDatosAsync()
    {
        if (Datos.FechaCheque is null)
        {
            ErrorFormulario = "Cargá la fecha del cheque.";
        }
        else if (Datos.Id is { } id)
        {
            await TerminarAsync(await api.ModificarChequeAsync(id, Datos.ADto()), () => $"Cheque {Datos.Banco.Numero} modificado.");
        }
        else if (Buscador.Elegida is null)
        {
            ErrorFormulario = "Elegí el cliente que lo entregó.";
        }
        else
        {
            await TerminarAsync(await api.IngresarChequeAsync(new NuevoChequeDto(Buscador.Elegida.Id, Datos.Importe ?? 0, Datos.FechaIngreso.ADia(), Datos.ADto())),
                () => $"Cheque {Datos.Banco.Numero} ingresado. No cambió la deuda del cliente.");
        }
    }

    /// <summary>Ver la historia completa del elegido.</summary>
    public event Action<ChequeDto>? SeguimientoPedido;

    [RelayCommand]
    public void VerSeguimiento()
    {
        if (Seleccionada is { } f)
        {
            SeguimientoPedido?.Invoke(f.Dato);
        }
    }

    // ---------- Rechazo ----------

    [ObservableProperty]
    private DateTime? fechaRechazo = DateTime.Today;

    [ObservableProperty]
    private string motivo = "";

    [ObservableProperty]
    private string entidad = "";

    [ObservableProperty]
    private string observacionesRechazo = "";

    public static IReadOnlyList<string> Motivos { get; } = ["Sin fondos", "Cuenta cerrada", "Firma no coincide", "Orden de no pagar", "Defecto formal"];

    [RelayCommand]
    public void PedirRechazo()
    {
        if (!PuedeRechazar)
        {
            return;
        }

        (FechaRechazo, Motivo, ObservacionesRechazo) = (DateTime.Today, "", "");
        Entidad = Seleccionada!.Dato.Destino ?? Seleccionada.Dato.Banco;
        AbrirFormulario("Rechazo");
    }

    [RelayCommand]
    public async Task RechazarAsync()
    {
        var d = Seleccionada!.Dato;
        await TerminarAsync(await api.RechazarChequeAsync(d.Id, new RechazarChequeDto(Motivo, FechaRechazo.ADia(), Entidad, ObservacionesRechazo)),
            () => $"Cheque {d.Numero} rechazado: {d.Importe:C2} volvieron a la cuenta corriente de {d.RazonSocial}.");
    }

    [RelayCommand]
    public Task VolverACarteraAsync() => DirectoAsync(PuedeVolverACartera, d => api.VolverACarteraAsync(d.Id), "volvió a la cartera");

    [RelayCommand]
    public Task DeshacerRechazoAsync() => DirectoAsync(PuedeDeshacerRechazo, d => api.DeshacerRechazoAsync(d.Id), "ya no está rechazado");

    private async Task DirectoAsync(bool puede, Func<ChequeDto, Task<ResultadoApi<ChequeDto>>> accion, string que)
    {
        if (!puede)
        {
            return;
        }

        var d = Seleccionada!.Dato;
        var r = await accion(d);
        if (r.Correcto)
        {
            await BuscarAsync();
            Mensaje = $"El cheque {d.Numero} {que}.";
        }
        else
        {
            Error = r.Error;
        }
    }

    TablaExportable? IExportable.Exportar() => new(Titulo,
        ["Ingreso", "Fecha cheque", "Clearing", "Número", "Banco", "Código", "Cliente", "Tipo", "Importe", "Estado", "Egreso", "Destino", "Rechazo", "Motivo"],
        Filas.Select(f => new object?[] { f.Dato.FechaIngreso, f.Dato.FechaCheque, f.Dato.Datos.FechaClearing, f.Dato.NumeroCompleto, f.BancoCompleto, f.Dato.ClienteCodigo,
            f.Dato.RazonSocial, f.Tipo, f.Dato.Importe, f.Dato.Estado, f.Dato.FechaEgreso, f.Dato.Destino, f.Dato.FechaRechazo, f.Dato.MotivoRechazo }).ToList());
}
