using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ErpRepuestos.Client.Comportamientos;
using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Client.Vistas;

/// <summary>La lista de pedidos para traer a la factura. Doble clic en cualquier dato de la línea la marca.</summary>
public partial class VistaPedidosPendientes : UserControl
{
    public VistaPedidosPendientes()
    {
        InitializeComponent();
        Lista.DoubleTapped += (_, e) =>
        {
            // En "C. agregar" el doble clic selecciona el número para escribir otro.
            if (Vm is { } vm && LineaDe(e.Source) is { } linea && !EnCantidad(e.Source))
            {
                vm.Alternar(linea);
            }
        };
        Lista.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None || Vm is not { } vm)
            {
                return;
            }

            e.Handled = true;
            if (EnCantidad(e.Source))
            {
                // Lo escrito ya quedó tomado: se vuelve a la lista, y el próximo Enter acepta.
                vm.Actual = LineaDe(e.Source) ?? vm.Actual;
                Enfocar();
                return;
            }

            vm.Confirmar(LineaDe(e.Source));
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.F12)
            {
                e.Handled = true;
                Vm?.Aceptar();
            }
        }, RoutingStrategies.Tunnel);
    }

    private PedidosPendientesViewModel? Vm => DataContext as PedidosPendientesViewModel;

    public void Enfocar() => CeldasGrilla.EnfocarLista(Lista);

    private static LineaPendiente? LineaDe(object? origen) => (origen as Control)?.DataContext as LineaPendiente;

    private static bool EnCantidad(object? origen) => (origen as Control)?.FindAncestorOfType<NumericUpDown>(includeSelf: true) is not null;
}
