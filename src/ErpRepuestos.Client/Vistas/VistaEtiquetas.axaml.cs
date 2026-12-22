using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ErpRepuestos.Client.Comportamientos;
using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Client.Vistas;

/// <summary>Código, Enter, cantidad, Enter y el foco vuelve al código: se cargan sin tocar el mouse.</summary>
public partial class VistaEtiquetas : UserControl
{
    private EtiquetasViewModel? vm;

    public VistaEtiquetas()
    {
        InitializeComponent();
        Listado.AlEnter(Lista, () =>
        {
            Buscador.Enfocar();
            return Task.CompletedTask;
        });
        AttachedToVisualTree += (_, _) => Buscador.Enfocar();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (vm is not null)
        {
            vm.CantidadPedida -= EnfocarCantidad;
        }

        vm = DataContext as EtiquetasViewModel;
        if (vm is not null)
        {
            vm.CantidadPedida += EnfocarCantidad;
        }
    }

    private void EnfocarCantidad() => Dispatcher.UIThread.Post(() =>
    {
        if (vm?.Seleccionada is { } fila)
        {
            Lista.ScrollIntoView(fila, null);
            Lista.UpdateLayout();
            Teclado.Enfocar(Lista.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(t => ReferenceEquals(t.DataContext, fila)));
        }
    }, DispatcherPriority.Background);
}
