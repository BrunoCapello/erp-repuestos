using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Compras;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>
/// Comprobantes recibidos (facturas y notas de proveedores) o consulta de órdenes de compra: buscar, ver el detalle, anular
/// con motivo, y desde ahí recibir la orden o hacer la nota de crédito.
/// </summary>
public sealed partial class ComprasRecibidasViewModel : PestanaViewModel, IExportable, IDependeDelModo
{
    private readonly IApiCompras api;
    private readonly bool puedeEditar;
    private readonly IApiArticulos? apiArticulos;

    /// <param name="apiArticulos">Para los filtros por marca y rubro de la planilla de órdenes.</param>
    public ComprasRecibidasViewModel(IApiCompras api, bool ordenes, bool puedeEditar = true, IApiArticulos? apiArticulos = null)
        : base(ordenes ? Titulos.OrdenesCompra : Titulos.ComprobantesRecibidos, "")
    {
        this.api = api;
        this.puedeEditar = puedeEditar;
        this.apiArticulos = apiArticulos;
        EsOrdenes = ordenes;
        desde = ordenes ? null : DateTime.Today.AddDays(-30);
    }

    public static IReadOnlyList<OpcionTexto> Tipos { get; } =
        [new("", "Todos"), new("Factura", "Facturas"), new("NotaCredito", "Notas de crédito"), new("NotaDebito", "Notas de débito")];

    /// <summary>"Recibir" en una orden o "Nota de crédito" en una factura: la ventana abre esa pantalla con el comprobante cargado.</summary>
    public event Action<CompraDto>? SiguientePedido;

    public bool EsOrdenes { get; }

    [ObservableProperty]
    private OpcionTexto tipo = Tipos[0];

    [ObservableProperty]
    private string texto = "";

    [ObservableProperty]
    private DateTime? desde;

    [ObservableProperty]
    private DateTime? hasta;

    [ObservableProperty]
    private bool anulados;

    // ---------- Filtros de la planilla de órdenes: un campo para cada cosa ----------

    /// <summary>Sin tildar se ven solo las que esperan mercadería.</summary>
    [ObservableProperty]
    private bool facturadas;

    /// <summary>Las fechas son las de entrega prevista.</summary>
    [ObservableProperty]
    private bool porEntrega;

    /// <summary>La barra: código, código de origen o descripción de un artículo que incluyan.</summary>
    [ObservableProperty]
    private string articulo = "";

    [ObservableProperty]
    private decimal? numeroDesde;

    [ObservableProperty]
    private decimal? numeroHasta;

    [ObservableProperty]
    private string usuario = "";

    public FiltroLista FiltroMarca { get; } = new("marca");

    public FiltroLista FiltroRubro { get; } = new("rubro");

    /// <summary>El primero es "Todos".</summary>
    public ObservableCollection<Opcion> Depositos { get; } = [new(null, "Todos")];

    [ObservableProperty]
    private Opcion? deposito;

    [ObservableProperty]
    private decimal totalPendiente;

    public async Task IniciarAsync()
    {
        Deposito = Depositos[0];
        if (EsOrdenes)
        {
            foreach (var d in (await api.ListarDepositosAsync()).Valor ?? [])
            {
                Depositos.Add(new Opcion(d.Id, d.Nombre));
            }

            foreach (var (nombre, filtro) in new[] { ("marcas", FiltroMarca), ("rubros", FiltroRubro) })
            {
                if (apiArticulos is not null)
                {
                    filtro.Cargar(((await apiArticulos.ListarClasificacionAsync(nombre, inactivos: false)).Valor ?? []).Select(c => new Opcion(c.Id, c.Nombre)));
                }
            }
        }

        await BuscarAsync();
    }

    [RelayCommand]
    public async Task LimpiarAsync()
    {
        Texto = Articulo = Usuario = "";
        Desde = Hasta = null;
        NumeroDesde = NumeroHasta = null;
        Facturadas = Anulados = PorEntrega = false;
        FiltroMarca.Todos = FiltroRubro.Todos = true;
        Deposito = Depositos[0];
        await BuscarAsync();
    }

    private FiltroComprasDto Filtro() => !EsOrdenes
        ? new FiltroComprasDto(Tipo.Valor, Desde.ADia(), Hasta.ADia(), Texto, null, false, Anulados)
        : new FiltroComprasDto("OrdenCompra", Desde.ADia(), Hasta.ADia(), Texto, Pendientes: !Facturadas, Anulados: Anulados, PorEntrega: PorEntrega,
            Articulo: Articulo, Marca: FiltroMarca.Id, Rubro: FiltroRubro.Id, NumeroDesde: (long?)NumeroDesde, NumeroHasta: (long?)NumeroHasta,
            DepositoId: Deposito?.Id, Usuario: Usuario);

    public ObservableCollection<CompraResumenDto> Filas { get; } = [];

    [ObservableProperty]
    private CompraResumenDto? seleccionada;

    [ObservableProperty]
    private decimal total;

    [ObservableProperty]
    private string resumen = "";

    [ObservableProperty]
    private string? error;

    [ObservableProperty]
    private string? mensaje;

    // ---------- Detalle ----------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Abierto), nameof(TextoTitulo), nameof(TextoEstado), nameof(TextoDatos), nameof(PuedeAnular), nameof(PuedeSeguir), nameof(VeEtiquetas))]
    private CompraDto? detalle;

    public bool Abierto => Detalle is not null;

    public string TextoTitulo => Detalle is not { } d ? "" : $"{d.Nombre} {d.NumeroCompleto} · {d.Fecha:dd/MM/yyyy}" + (EsOrdenes ? $" · {d.Estado}" : "");

    public string? TextoEstado => Detalle is not { Anulado: true } d ? null : $"Anulado por {d.AnuladoPor} el {d.AnuladoEn?.ToLocalTime():dd/MM/yyyy HH:mm}: {d.MotivoAnulacion}";

    public string TextoDatos => Detalle is not { } d ? "" : string.Join("  ·  ", new[]
    {
        EsOrdenes ? null : d.CuentaCorriente ? "Cuenta corriente" : "Contado", d.ClaseComprobante, Dato("Cuenta", d.CuentaContable), Dato("Transporte", d.Transporte), Dato("Atención", d.Atencion),
        Dato("Recibida", d.FechaRecepcion), Dato("Vence", d.FechaVencimiento), Dato("Entrega prevista", d.FechaEntrega), Dato("IVA del", d.FechaImputable),
        d.Cotizacion is { } c ? $"Dólar pactado: {c:N2}" : null, EsOrdenes || d.MueveStock ? null : "No movió stock", Dato("Cargó", d.Usuario),
    }.Where(t => t is not null));

    public bool PuedeAnular => puedeEditar && Detalle is { Anulado: false, Estado: not "Recibida" };

    public bool PuedeSeguir => puedeEditar && PuedeCargarFactura && Detalle is { Anulado: false } d && (EsOrdenes ? d.Estado != "Recibida" : d.Tipo == "Factura");

    /// <summary>Lo que sigue es siempre una factura o una nota: quien solo hace órdenes no lo ve.</summary>
    public bool PuedeCargarFactura { get; set; } = true;

    public string TextoSeguir => EsOrdenes ? "Recibir (cargar la factura)" : "Nota de crédito";

    [ObservableProperty]
    private bool mostrarAnular;

    [ObservableProperty]
    private string motivoAnulacion = "";

    private static string? Dato(string nombre, string? valor) => valor is null ? null : $"{nombre}: {valor}";

    private static string? Dato(string nombre, DateOnly? valor) => valor is { } v ? $"{nombre}: {v:dd/MM/yyyy}" : null;

    [RelayCommand]
    public async Task BuscarAsync()
    {
        Error = null;
        if (new[] { FiltroMarca, FiltroRubro }.FirstOrDefault(f => f.Invalido) is { } invalido)
        {
            Error = $"No hay ninguna opción de {invalido.Nombre} que se llame \"{invalido.Valor}\".";
            return;
        }

        var r = await api.ComprasAsync(Filtro());
        if (!r.Correcto)
        {
            Error = r.Error;
            return;
        }

        var antes = Seleccionada?.Id;
        Filas.Clear();
        foreach (var c in r.Valor!)
        {
            Filas.Add(c);
        }

        Seleccionada = Filas.FirstOrDefault(f => f.Id == antes) ?? Filas.FirstOrDefault();
        Total = Filas.Where(f => !f.Estado.StartsWith("Anulad", StringComparison.Ordinal)).Sum(f => f.TotalPesos);
        TotalPendiente = Filas.Sum(f => f.PendientePesos);
        Resumen = Filas.Count >= 1000 ? "Se ven los 1000 más nuevos: acotá con los filtros." : $"{Filas.Count} {(EsOrdenes ? Filas.Count == 1 ? "orden" : "órdenes" : Filas.Count == 1 ? "comprobante" : "comprobantes")}. Doble clic o Enter para ver el detalle.";
    }

    /// <summary>Doble clic o Enter.</summary>
    [RelayCommand]
    public async Task AbrirAsync()
    {
        if (Seleccionada is not { } s)
        {
            return;
        }

        Error = Mensaje = null;
        MostrarAnular = false;
        var r = await api.CompraAsync(s.Id);
        Error = r.Error;
        Detalle = r.Valor;
    }

    [RelayCommand]
    public void Imprimir()
    {
        if (Detalle is { } d)
        {
            PedirImpresion(ClaseImpreso.Compra, d.Id);
        }
    }

    /// <summary>Quien puede imprimir etiquetas. Lo define la ventana, que conoce los permisos.</summary>
    public bool PuedeEtiquetar { get; set; }

    /// <summary>Al recibir mercadería: una etiqueta por unidad comprada.</summary>
    public event Action<CompraDto>? EtiquetasPedidas;

    public bool VeEtiquetas => PuedeEtiquetar && Detalle is { Anulado: false, Tipo: "Factura" } d && d.Items.Any(i => i.ArticuloId is not null);

    [RelayCommand]
    public void Etiquetas()
    {
        if (Detalle is { } d)
        {
            EtiquetasPedidas?.Invoke(d);
        }
    }

    [RelayCommand]
    public async Task VolverAsync()
    {
        Detalle = null;
        MostrarAnular = false;
        await BuscarAsync();
    }

    [RelayCommand]
    public void Seguir()
    {
        if (Detalle is { } d)
        {
            SiguientePedido?.Invoke(d);
        }
    }

    [RelayCommand]
    public void PedirAnular() => (MotivoAnulacion, MostrarAnular) = ("", true);

    [RelayCommand]
    public void NoAnular() => MostrarAnular = false;

    [RelayCommand]
    public async Task AnularAsync()
    {
        Error = null;
        if (string.IsNullOrWhiteSpace(MotivoAnulacion))
        {
            Error = "Cargá el motivo de la anulación.";
            return;
        }

        var r = await api.AnularCompraAsync(Detalle!.Id, MotivoAnulacion);
        if (!r.Correcto)
        {
            Error = r.Error;
            return;
        }

        MostrarAnular = false;
        Detalle = r.Valor;
        Mensaje = $"{r.Valor!.NumeroCompleto} anulado.";
    }

    TablaExportable? IExportable.Exportar() => EsOrdenes
        ? new(Titulo, ["Número", "Fecha", "Entrega", "Código", "Proveedor", "Teléfono", "Total en pesos", "Pendiente en pesos", "Estado", "Depósito", "Usuario", "Observaciones"],
            Filas.Select(f => new object?[] { f.NumeroCompleto, f.Fecha, f.Vence, f.ProveedorCodigo, f.RazonSocial, f.Telefono, f.TotalPesos, f.PendientePesos, f.Estado, f.Deposito, f.Usuario, f.Observaciones }).ToList())
        : new(Titulo, ["Fecha", "Número", "Vence", "Código", "Razón social", "Clase", "Estado", "Moneda", "Neto", "IVA", "Total", "Total en pesos"],
        Filas.Select(f => new object?[] { f.Fecha, f.NumeroCompleto, f.Vence, f.ProveedorCodigo, f.RazonSocial, f.ClaseComprobante, f.Estado, f.Moneda, f.Neto, f.Iva, f.Total, f.TotalPesos }).ToList());
}
