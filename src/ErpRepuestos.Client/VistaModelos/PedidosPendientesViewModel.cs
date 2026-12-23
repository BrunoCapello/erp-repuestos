using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Contratos.Ventas;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Una línea de "Pedidos pendientes de facturar": el encabezado de un pedido o uno de sus artículos.</summary>
public sealed partial class LineaPendiente(PendienteFacturarDto pedido, ItemPendienteDto? item, string cliente, decimal precioLista) : ObservableObject
{
    public PendienteFacturarDto Pedido { get; } = pedido;

    /// <summary>null: es el encabezado del pedido.</summary>
    public ItemPendienteDto? Item { get; } = item;

    public bool EsEncabezado => Item is null;

    public bool EsItem => Item is not null;

    public string Texto => Item is { } i ? i.Articulo.Descripcion : $"{cliente} - {Pedido.Nombre} {Pedido.NumeroCompleto} - Fecha: {Pedido.Fecha:dd/MM/yyyy}";

    /// <summary>Va a la factura, con todo lo pendiente. Las cantidades se definen en la nota de pedido, no acá.</summary>
    [ObservableProperty]
    private bool elegida;

    public decimal Cantidad => Item?.Pendiente ?? 0;

    /// <summary>
    /// No alcanza el stock contando los otros pedidos. El remanente ya descuenta las notas de pedido, incluida esta; los
    /// remitos no.
    /// </summary>
    public bool SinStock => Item is { } i && i.Articulo.Remanente < (Pedido.EsRemito ? i.Pendiente : 0);

    public bool PrecioMenor => Item is { } i && i.PrecioUnitario < precioLista - 0.01m;

    public bool PrecioMayor => Item is { } i && i.PrecioUnitario > precioLista + 0.01m;
}

/// <summary>
/// "Pedidos pendientes de facturar": cada pedido del cliente con sus artículos. Doble clic en la línea del pedido lleva
/// todo; en un artículo, solo ese. Con el teclado: Enter marca y otro Enter, ya marcado, acepta.
/// </summary>
public sealed partial class PedidosPendientesViewModel : ObservableObject
{
    private readonly List<LineaPendiente> todas = [];

    /// <summary>Se tocó Aceptar con algo elegido.</summary>
    public event Action? Aceptado;

    public event Action? Cancelado;

    public ObservableCollection<LineaPendiente> Lineas { get; } = [];

    [ObservableProperty]
    private string titulo = "Pedidos pendientes de facturar";

    [ObservableProperty]
    private LineaPendiente? actual;

    [ObservableProperty]
    private DateTime? desde;

    [ObservableProperty]
    private DateTime? hasta;

    [ObservableProperty]
    private string numero = "";

    /// <summary>La barra: código, código de origen o descripción. Filtra mientras se escribe.</summary>
    [ObservableProperty]
    private string articulo = "";

    /// <summary>Sin agrupar se ven solo los artículos.</summary>
    [ObservableProperty]
    private bool agrupado = true;

    [ObservableProperty]
    private string? error;

    public IReadOnlyList<LineaPendiente> Elegidas => todas.Where(l => l.Elegida).ToList();

    public int TotalLineas => todas.Count(l => l.Elegida);

    public decimal TotalArticulos => todas.Where(l => l.Elegida).Sum(l => l.Cantidad);

    /// <summary>Con la bonificación de cada artículo, sin el descuento general ni los impuestos.</summary>
    public decimal TotalMonto => todas.Where(l => l.Elegida)
        .Sum(l => Math.Round(l.Cantidad * l.Item!.PrecioUnitario * (1 - (l.Item.Bonificacion / 100m)), 2));

    /// <param name="precioLista">El precio de hoy en la lista del cliente, para marcar los que cambiaron.</param>
    public void Cargar(string queEs, string cliente, IEnumerable<PendienteFacturarDto> pedidos, Func<ArticuloVentaDto, decimal> precioLista)
    {
        foreach (var l in todas)
        {
            l.PropertyChanged -= AlCambiar;
        }

        todas.Clear();
        Titulo = queEs;
        Error = null;
        Desde = Hasta = null;
        Numero = Articulo = "";
        Agrupado = true;
        foreach (var p in pedidos)
        {
            todas.Add(new LineaPendiente(p, null, cliente, 0));
            foreach (var i in p.Items)
            {
                var linea = new LineaPendiente(p, i, cliente, precioLista(i.Articulo));
                linea.PropertyChanged += AlCambiar;
                todas.Add(linea);
            }
        }

        Filtrar();
        Totalizar();
    }

    /// <summary>Doble clic: en el pedido marca todos sus artículos (o los desmarca, si ya lo estaban); en un artículo, solo ese.</summary>
    [RelayCommand]
    public void Alternar(LineaPendiente? linea)
    {
        linea ??= Actual;
        if (linea is null)
        {
            return;
        }

        Error = null;
        var lineas = DeLaLinea(linea);
        var marcar = lineas.Any(l => !l.Elegida);
        foreach (var l in lineas)
        {
            l.Elegida = marcar;
        }
    }

    /// <summary>Enter en una línea: la marca; si ya está marcada, acepta.</summary>
    public void Confirmar(LineaPendiente? linea)
    {
        linea ??= Actual;
        if (linea is not null && DeLaLinea(linea).All(l => l.Elegida))
        {
            Aceptar();
        }
        else
        {
            Alternar(linea);
        }
    }

    [RelayCommand]
    public void Aceptar()
    {
        if (TotalLineas == 0)
        {
            Error = "Hacé doble clic en el pedido para llevarlo entero, o en los artículos que quieras.";
            return;
        }

        // El descuento general es uno solo por factura.
        if (Elegidas.Select(l => l.Pedido.DescuentoPorcentaje).Distinct().Count() > 1)
        {
            Error = "Los pedidos elegidos tienen distinto descuento general: facturalos por separado.";
            return;
        }

        Aceptado?.Invoke();
    }

    [RelayCommand]
    public void Cancelar() => Cancelado?.Invoke();

    /// <summary>Los artículos que se ven de un pedido, o el artículo solo.</summary>
    private List<LineaPendiente> DeLaLinea(LineaPendiente linea) =>
        linea.EsItem ? [linea] : Lineas.Where(l => l.EsItem && l.Pedido.Id == linea.Pedido.Id).ToList();

    private void AlCambiar(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LineaPendiente.Elegida))
        {
            Totalizar();
        }
    }

    private void Totalizar()
    {
        OnPropertyChanged(nameof(TotalLineas));
        OnPropertyChanged(nameof(TotalArticulos));
        OnPropertyChanged(nameof(TotalMonto));
    }

    partial void OnDesdeChanged(DateTime? value) => Filtrar();

    partial void OnHastaChanged(DateTime? value) => Filtrar();

    partial void OnNumeroChanged(string value) => Filtrar();

    partial void OnArticuloChanged(string value) => Filtrar();

    partial void OnAgrupadoChanged(bool value) => Filtrar();

    private void Filtrar()
    {
        var pedido = Numero.Trim();
        var buscado = Articulo.Trim();
        var palabras = buscado.Split([' ', '%'], StringSplitOptions.RemoveEmptyEntries);
        bool Coincide(ItemPendienteDto i) => i.Articulo.Codigo.StartsWith(buscado, StringComparison.OrdinalIgnoreCase)
            || i.CodigosOrigen?.Any(c => c.Contains(buscado, StringComparison.OrdinalIgnoreCase)) == true
            || palabras.All(p => i.Articulo.Descripcion.Contains(p, StringComparison.OrdinalIgnoreCase));
        var visibles = todas.Where(l => l.EsItem
            && (Desde is not { } d || l.Pedido.Fecha >= DateOnly.FromDateTime(d))
            && (Hasta is not { } h || l.Pedido.Fecha <= DateOnly.FromDateTime(h))
            && l.Pedido.NumeroCompleto.Contains(pedido, StringComparison.OrdinalIgnoreCase)
            && Coincide(l.Item!)).ToHashSet();

        // Lo que se deja de ver no va a la factura sin que se note.
        foreach (var oculta in todas.Where(l => l.Elegida && !visibles.Contains(l)))
        {
            oculta.Elegida = false;
        }

        var antes = Actual;
        Lineas.Clear();
        foreach (var l in todas.Where(l => l.EsItem ? visibles.Contains(l) : Agrupado && visibles.Any(v => v.Pedido.Id == l.Pedido.Id)))
        {
            Lineas.Add(l);
        }

        Actual = antes is not null && Lineas.Contains(antes) ? antes : Lineas.FirstOrDefault();
    }
}
