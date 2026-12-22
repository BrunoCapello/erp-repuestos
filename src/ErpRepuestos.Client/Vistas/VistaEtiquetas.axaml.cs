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
        Listado.AlEnter(Busqueda, () => vm?.BuscarAsync() ?? Task.CompletedTask);
        Listado.AlAbrir(Encontrados, () => vm?.ElegirAsync() ?? Task.CompletedTask);
        Listado.AlEnter(Lista, () =>
        {
            Teclado.Enfocar(Busqueda);
            return Task.CompletedTask;
        });
        Listado.AlEscape(this, () =>
        {
            if (vm is not { Eligiendo: true })
            {
                return false;
            }

            vm.CerrarBusqueda();
            return true;
        });
        AttachedToVisualTree += (_, _) => Enfocar("Busqueda");
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (vm is not null)
        {
            vm.FocoPedido -= Enfocar;
        }

        vm = DataContext as EtiquetasViewModel;
        if (vm is not null)
        {
            vm.FocoPedido += Enfocar;
        }
    }

    private void Enfocar(string campo) => Dispatcher.UIThread.Post(() =>
    {
        switch (campo)
        {
            case "Encontrados":
                Encontrados.Focus();
                break;
            case "Cantidad" when vm?.Seleccionada is { } fila:
                Lista.ScrollIntoView(fila, null);
                Lista.UpdateLayout();
                Teclado.Enfocar(Lista.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(t => ReferenceEquals(t.DataContext, fila)));
                break;
            default:
                Teclado.Enfocar(Busqueda);
                break;
        }
    }, DispatcherPriority.Background);
}
