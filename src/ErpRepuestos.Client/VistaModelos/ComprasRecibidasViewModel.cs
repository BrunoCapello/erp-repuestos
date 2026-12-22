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

    public ComprasRecibidasViewModel(IApiCompras api, bool ordenes, bool puedeEditar = true)
        : base(ordenes ? Titulos.OrdenesCompra : Titulos.ComprobantesRecibidos, "")
    {
        this.api = api;
        this.puedeEditar = puedeEditar;
        EsOrdenes = ordenes;
        pendientes = ordenes;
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

    /// <summary>Solo las órdenes que esperan mercadería.</summary>
    [ObservableProperty]
    private bool pendientes;

    [ObservableProperty]
    private bool anulados;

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

    public bool PuedeSeguir => puedeEditar && Detalle is { Anulado: false } d && (EsOrdenes ? d.Estado != "Recibida" : d.Tipo == "Factura");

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
        var r = await api.ComprasAsync(new FiltroComprasDto(EsOrdenes ? "OrdenCompra" : Tipo.Valor, Desde.ADia(), Hasta.ADia(), Texto, null, EsOrdenes && Pendientes, Anulados));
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
        Resumen = Filas.Count >= 1000 ? "Se ven los 1000 más nuevos: acotá con los filtros." : $"{Filas.Count} comprobante{(Filas.Count == 1 ? "" : "s")}. Doble clic o Enter para ver el detalle.";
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

    TablaExportable? IExportable.Exportar() => new(Titulo, ["Fecha", "Número", EsOrdenes ? "Entrega" : "Vence", "Código", "Razón social", "Clase", "Estado", "Moneda", "Neto", "IVA", "Total", "Total en pesos"],
        Filas.Select(f => new object?[] { f.Fecha, f.NumeroCompleto, f.Vence, f.ProveedorCodigo, f.RazonSocial, f.ClaseComprobante, f.Estado, f.Moneda, f.Neto, f.Iva, f.Total, f.TotalPesos }).ToList());
}
