using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ErpRepuestos.Client.Comportamientos;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Client.Vistas;

public partial class VistaCuentaCorriente : UserControl
{
    public VistaCuentaCorriente()
    {
        InitializeComponent();
        Exportar.Click += async (_, _) => await Exportador.GuardarAsync(this);
        AttachedToVisualTree += (_, _) => Buscador.EnfocarCodigo();

        // Enter en Pago vacío carga todo; con importe, el primero selecciona y el segundo pasa al que sigue.
        Grilla.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None || Vm is not { } vm
                || (e.Source as Control)?.FindAncestorOfType<NumericUpDown>(includeSelf: true) is not { DataContext: RenglonDeuda renglon } campo)
            {
                return;
            }

            e.Handled = true;
            if (Equals(campo.Tag, "Descuento"))
            {
                Enfocar("Pago", renglon);
            }
            else if (campo.Value is null or 0 || Teclado.TodoSeleccionado(campo))
            {
                vm.EnterEnPago(renglon);
            }
        }, RoutingStrategies.Bubble, handledEventsToo: true);

        // Un clic en cualquier parte de la factura la elige: el foco va a su Pago y con Enter se carga la deuda.
        Grilla.AddHandler(PointerReleasedEvent, (_, e) =>
        {
            if (e.InitialPressMouseButton == MouseButton.Left && e.Source is Control { DataContext: RenglonDeuda { SePaga: true } renglon } origen
                && origen.FindAncestorOfType<NumericUpDown>(includeSelf: true) is null)
            {
                Enfocar("Pago", renglon);
            }
        }, RoutingStrategies.Bubble, handledEventsToo: true);

        Listado.AlEscape(this, () =>
        {
            if (Vm is not { MostrarCobro: true } vm)
            {
                return false;
            }

            if (vm.Medios.MostrarCartera)
            {
                vm.Medios.CerrarCartera();
                return true;
            }

            vm.CancelarCobro();
            return true;
        });
    }

    private CuentaCorrienteViewModel? Vm => DataContext as CuentaCorrienteViewModel;

    private CuentaCorrienteViewModel? anterior;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (anterior is not null)
        {
            anterior.FocoPedido -= Enfocar;
        }

        anterior = Vm;
        if (anterior is not null)
        {
            anterior.FocoPedido += Enfocar;
        }
    }

    private void Enfocar(string campo, RenglonDeuda? renglon)
    {
        if (campo == "Cobro")
        {
            Medios.EnfocarPrimero();
        }
        else if (renglon is not null)
        {
            Dispatcher.UIThread.Post(() =>
            {
                var fila = Grilla.ContainerFromItem(renglon);
                fila?.BringIntoView();
                Teclado.Enfocar(fila?.GetVisualDescendants().OfType<NumericUpDown>().FirstOrDefault(n => Equals(n.Tag, campo)));
            }, DispatcherPriority.Background);
        }
    }
}
