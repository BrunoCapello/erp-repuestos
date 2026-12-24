using System.Collections.ObjectModel;
using Avalonia.Data.Converters;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Ventas;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Una fila de los comprobantes emitidos.</summary>
public sealed record FilaComprobante(ComprobanteResumenDto Dato)
{
    public string Condicion => Dato.Tipo is "NotaPedido" or "Remito" ? "" : Dato.CondicionVenta == "CuentaCorriente" ? "Cuenta corriente" : "Contado";

    public string Estado => Dato.Anulado ? "Anulado" : Dato.SinFacturar ? "Sin facturar" : Dato.CaePendiente ? "Espera CAE" : "";
}

/// <summary>
/// Comprobantes emitidos y Remitos sin facturar: buscar, ver el detalle, anular con motivo (notas de pedido y remitos)
/// y hacer la nota de crédito de una factura.
/// </summary>
public sealed partial class ComprobantesViewModel : PestanaViewModel, IExportable, IDependeDelModo
{
    private readonly IApiVentas api;

    /// <param name="soloRemitos">"Remitos sin facturar": arranca filtrado y sin fechas.</param>
    public ComprobantesViewModel(IApiVentas api, bool soloRemitos = false)
        : base(soloRemitos ? Titulos.RemitosSinFacturar : Titulos.ComprobantesEmitidos, "")
    {
        this.api = api;
        tipoElegido = Tipos[0];
        if (soloRemitos)
        {
            tipoElegido = Tipos.First(t => t.Valor == nameof(TipoComprobante.Remito));
            sinFacturar = true;
        }
        else
        {
            desde = DateTime.Today.AddDays(-7);
        }
    }

    public static IReadOnlyList<OpcionTexto> Tipos { get; } =
    [
        new("", "Todos"), new("Factura", "Facturas y presupuestos"), new("NotaCredito", "Notas de crédito"), new("NotaDebito", "Notas de débito"),
        new("NotaPedido", "Notas de pedido"), new("Remito", "Remitos"),
    ];

    public static IValueConverter NombreMedio { get; } =
        new FuncValueConverter<string?, string?>(m => Enum.TryParse<MedioPago>(m, out var medio) ? medio.Nombre() : m);

    /// <summary>Se pide desde el detalle de una factura: la ventana abre la nota de crédito ya cargada.</summary>
    public event Action<ComprobanteDto>? NotaCreditoPedida;

    [ObservableProperty]
    private OpcionTexto tipoElegido;

    [ObservableProperty]
    private string texto = "";

    [ObservableProperty]
    private DateTime? desde;

    [ObservableProperty]
    private DateTime? hasta;

    [ObservableProperty]
    private bool sinFacturar;

    public ObservableCollection<FilaComprobante> Filas { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AbrirCommand))]
    private FilaComprobante? seleccionada;

    [ObservableProperty]
    private string resumen = "";

    [ObservableProperty]
    private string? error;

    [ObservableProperty]
    private string? mensaje;

    // ---------- Detalle ----------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Abierto), nameof(TextoTitulo), nameof(TextoEstado), nameof(PuedeAnular), nameof(PuedeNotaCredito), nameof(TextoCampos))]
    private ComprobanteDto? detalle;

    public bool Abierto => Detalle is not null;

    public string TextoTitulo => Detalle is not { } d ? "" : $"{d.Nombre} {d.NumeroCompleto} · {d.Fecha:dd/MM/yyyy}";

    public string? TextoEstado => Detalle is { CaePendiente: true } p ? $"Todavía no vale como factura: espera el CAE. {p.MensajeArca}"
        : Detalle is not { Anulado: true } d ? null
        : $"Anulado por {d.AnuladoPor} el {d.AnuladoEn?.ToLocalTime():dd/MM/yyyy HH:mm}" + (d.MotivoAnulacion is null ? "" : $": {d.MotivoAnulacion}");

    /// <summary>Clase, cuenta, transporte y demás datos que tenga.</summary>
    public string TextoCampos => Detalle is not { } d ? "" : string.Join("  ·  ", new[]
    {
        d.ClaseComprobante, d.CuentaContable is null ? null : $"Cuenta: {d.CuentaContable}", d.Transporte is null ? null : $"Transporte: {d.Transporte}",
        d.FechaVencimiento is null ? null : $"Vence: {d.FechaVencimiento:dd/MM/yyyy}", d.FechaEntrega is null ? null : $"Entrega: {d.FechaEntrega:dd/MM/yyyy}",
        d.DescuentoImporte == 0 ? null : $"Descuento: {d.DescuentoImporte:C2}",
        d.Bultos is null ? null : $"Bultos: {d.Bultos}",
        d.Cae is null ? null : $"CAE: {d.Cae} (vence {d.CaeVencimiento:dd/MM/yyyy})",
        d.ValidaCuentaCorriente ? null : "Sin validar cuenta corriente",
    }.Concat((d.OtrasCuentas ?? []).Select(o => $"{o.Cuenta}: {o.Importe:C2}"))
     .Concat((d.CamposDinamicos ?? []).Select(c => $"{c.Nombre}: {c.Valor}")).Where(t => t is not null));

    public bool PuedeAnular => Detalle is { Anulado: false, Tipo: "NotaPedido" or "Remito" };

    public bool PuedeNotaCredito => Detalle is { Tipo: "Factura" } && NotaCreditoPedida is not null;

    [ObservableProperty]
    private bool mostrarAnular;

    [ObservableProperty]
    private string motivoAnulacion = "";

    public Task IniciarAsync() => BuscarAsync();

    private int ultimaBusqueda;

    [RelayCommand]
    public async Task BuscarAsync()
    {
        Error = null;
        var pedido = ++ultimaBusqueda;
        var r = await api.BuscarComprobantesAsync(new FiltroComprobantesDto(
            Desde is { } d ? DateOnly.FromDateTime(d) : null, Hasta is { } h ? DateOnly.FromDateTime(h) : null,
            null, TipoElegido.Valor, 1, 200, Texto, SinFacturar));
        if (pedido != ultimaBusqueda)
        {
            return; // Ya se pidió otra: esta respuesta es vieja.
        }

        if (!r.Correcto)
        {
            Error = r.Error;
            return;
        }

        var antes = Seleccionada?.Dato.Id;
        Filas.Clear();
        foreach (var c in r.Valor!.Items)
        {
            Filas.Add(new FilaComprobante(c));
        }

        Seleccionada = Filas.FirstOrDefault(f => f.Dato.Id == antes) ?? Filas.FirstOrDefault();
        Resumen = r.Valor.Total > Filas.Count
            ? $"Se ven los {Filas.Count} más nuevos de {r.Valor.Total}: acotá con los filtros."
            : $"{Filas.Count} comprobante{(Filas.Count == 1 ? "" : "s")}";
    }

    private bool HaySeleccionada() => Seleccionada is not null;

    /// <summary>Doble clic o Enter: el detalle.</summary>
    [RelayCommand(CanExecute = nameof(HaySeleccionada))]
    public async Task AbrirAsync()
    {
        Error = Mensaje = null;
        var r = await api.ObtenerComprobanteAsync(Seleccionada!.Dato.Id);
        if (!r.Correcto)
        {
            Error = r.Error;
            return;
        }

        MostrarAnular = false;
        Detalle = r.Valor;
    }

    [RelayCommand]
    public void Imprimir()
    {
        if (Detalle is { } d)
        {
            PedirImpresion(ClaseImpreso.Venta, d.Id);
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
    public void PedirAnular()
    {
        MotivoAnulacion = "";
        MostrarAnular = true;
    }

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

        var r = await api.AnularComprobanteAsync(Detalle!.Id, MotivoAnulacion);
        if (!r.Correcto)
        {
            Error = r.Error;
            return;
        }

        MostrarAnular = false;
        Detalle = r.Valor;
        Mensaje = $"{r.Valor!.NumeroCompleto} anulado.";
    }

    [RelayCommand]
    public void HacerNotaCredito()
    {
        if (Detalle is { } d)
        {
            NotaCreditoPedida?.Invoke(d);
        }
    }

    public TablaExportable Exportar() => new(Titulo, ["Fecha", "Comprobante", "Número", "Código", "Razón social", "Vendedor", "Condición", "Estado", "Total"],
        Filas.Select(f => new object?[] { f.Dato.Fecha, f.Dato.Nombre, f.Dato.NumeroCompleto, f.Dato.ClienteCodigo, f.Dato.RazonSocial, f.Dato.Vendedor,
            f.Condicion, f.Estado, f.Dato.Total }).ToList());

    TablaExportable? IExportable.Exportar() => Exportar();
}
