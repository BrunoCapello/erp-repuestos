using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ErpRepuestos.Client.Comportamientos;
using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Client.Vistas;

public partial class VistaMediosPago : UserControl
{
    public VistaMediosPago()
    {
        InitializeComponent();

        // Va antes que el monto: con el campo vacío, Enter carga lo que falta.
        Lista.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && DataContext is MediosPagoViewModel vm
                && (e.Source as Control)?.FindAncestorOfType<NumericUpDown>(includeSelf: true) is { Tag: "Monto", DataContext: RenglonMedio renglon })
            {
                e.Handled = vm.Enter(renglon);
            }
        }, RoutingStrategies.Tunnel);
    }

    /// <summary>Lleva el foco al primer monto (efectivo).</summary>
    public void EnfocarPrimero() => Dispatcher.UIThread.Post(
        () => Teclado.Enfocar(Lista.GetVisualDescendants().OfType<NumericUpDown>().FirstOrDefault(n => Equals(n.Tag, "Monto"))), DispatcherPriority.Background);
}
