using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using ErpRepuestos.Client.Comportamientos;
using ErpRepuestos.Contratos.Ventas;

namespace ErpRepuestos.Client.Vistas;

/// <summary>"Selección de artículos" para vender: la usan la factura y la planilla de notas de pedido.</summary>
public partial class VistaSeleccionArticulos : UserControl
{
    public static readonly StyledProperty<IEnumerable<ArticuloVentaDto>?> ArticulosProperty =
        AvaloniaProperty.Register<VistaSeleccionArticulos, IEnumerable<ArticuloVentaDto>?>(nameof(Articulos));

    public static readonly StyledProperty<ArticuloVentaDto?> ElegidoProperty =
        AvaloniaProperty.Register<VistaSeleccionArticulos, ArticuloVentaDto?>(nameof(Elegido), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<bool> ConIvaProperty = AvaloniaProperty.Register<VistaSeleccionArticulos, bool>(nameof(ConIva));

    public VistaSeleccionArticulos()
    {
        InitializeComponent();
        Listado.AlAbrir(Lista, () =>
        {
            Confirmado?.Invoke();
            return Task.CompletedTask;
        });
    }

    /// <summary>Enter o doble clic.</summary>
    public event Action? Confirmado;

    public IEnumerable<ArticuloVentaDto>? Articulos
    {
        get => GetValue(ArticulosProperty);
        set => SetValue(ArticulosProperty, value);
    }

    public ArticuloVentaDto? Elegido
    {
        get => GetValue(ElegidoProperty);
        set => SetValue(ElegidoProperty, value);
    }

    /// <summary>El precio que se muestra: con IVA (factura B y presupuesto) o sin IVA (factura A).</summary>
    public bool ConIva
    {
        get => GetValue(ConIvaProperty);
        set => SetValue(ConIvaProperty, value);
    }

    public void Enfocar() => CeldasGrilla.EnfocarLista(Lista);
}
