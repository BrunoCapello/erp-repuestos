using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using ErpRepuestos.Client.Comportamientos;
using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Client.Vistas;

public partial class VistaGenerarOrden : UserControl
{
    private GenerarOrdenViewModel? vm;

    public VistaGenerarOrden()
    {
        InitializeComponent();
        Listado.AlAbrir(Lista, () => vm?.AbrirPreciosAsync() ?? Task.CompletedTask);
        Listado.AlAbrir(AComprar, () => vm?.CorregirAsync() ?? Task.CompletedTask);

        // Acá un solo Enter alcanza: se entra con todo seleccionado y no hay otro campo para cargar.
        Listado.AlEnter(Cantidad, () =>
        {
            vm?.AceptarCantidad();
            return Task.CompletedTask;
        });
        Listado.AlEscape(this, () =>
        {
            if (vm is not { MostrarPrecios: true })
            {
                return false;
            }

            vm.CerrarPrecios();
            return true;
        });
        AComprar.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Delete)
            {
                e.Handled = true;
                vm?.Quitar(null);
            }
        };

        // El menú es de la fila en la que se hizo clic, no de la que estaba elegida.
        Lista.AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (vm is not null && e.GetCurrentPoint(this).Properties.IsRightButtonPressed && (e.Source as Control)?.DataContext is FilaProveedor fila)
            {
                vm.Seleccionada = fila;
            }
        }, RoutingStrategies.Tunnel);
        foreach (var columna in Lista.Columns.Where(c => c.Header is string))
        {
            var opcion = new MenuItem { Header = columna.Header };
            opcion.Click += (_, _) => columna.Sort(ListSortDirection.Ascending);
            OrdenarPor.Items.Add(opcion);
        }

        AttachedToVisualTree += (_, _) =>
        {
            if (vm is { Filas.Count: 0 })
            {
                Buscador.EnfocarCodigo();
            }
        };
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (vm is not null)
        {
            vm.FocoPedido -= Enfocar;
        }

        vm = DataContext as GenerarOrdenViewModel;
        if (vm is not null)
        {
            vm.FocoPedido += Enfocar;
        }
    }

    private void Enfocar(string campo)
    {
        switch (campo)
        {
            case "Proveedor":
                Buscador.EnfocarCodigo();
                break;
            case "Cantidad":
                Teclado.Enfocar(Cantidad);
                break;
            case "Lista":
                Dispatcher.UIThread.Post(() => Lista.Focus(), DispatcherPriority.Background);
                break;
            default:
                Teclado.Enfocar(Actualizar);
                break;
        }
    }
}
