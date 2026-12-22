using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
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
            if (Vm is { } vm && LineaDe(e.Source) is { } linea)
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
}
