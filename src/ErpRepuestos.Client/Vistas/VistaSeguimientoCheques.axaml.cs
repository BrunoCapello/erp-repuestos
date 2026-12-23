using Avalonia.Controls;
using Avalonia.Threading;
using ErpRepuestos.Client.Comportamientos;
using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Client.Vistas;

public partial class VistaSeguimientoCheques : UserControl
{
    public VistaSeguimientoCheques()
    {
        InitializeComponent();
        Listado.AlEnter(Numero, async () =>
        {
            if (DataContext is SeguimientoChequesViewModel vm)
            {
                await vm.BuscarAsync();
                Numero.SelectAll();
            }
        });
        AttachedToVisualTree += (_, _) => Dispatcher.UIThread.Post(() => Teclado.Enfocar(Numero), DispatcherPriority.Background);
    }
}
