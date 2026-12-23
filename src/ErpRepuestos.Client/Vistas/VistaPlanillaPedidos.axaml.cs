using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ErpRepuestos.Client.Comportamientos;
using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Client.Vistas;

/// <summary>
/// Teclado de la planilla de notas de pedido. Enter confirma lo escrito y pasa al campo siguiente; si no se
/// tocó nada, en Preparado pone lo pendiente y en los demás selecciona el contenido. Las flechas cambian de renglón; en el código, un Enter busca el artículo (código, código de origen o descripción).
/// </summary>
public partial class VistaPlanillaPedidos : UserControl
{
    private PlanillaPedidosViewModel? vm;

    public VistaPlanillaPedidos()
    {
        InitializeComponent();
        Busqueda.AddHandler(KeyDownEvent, async (_, e) =>
        {
            if (e.Key == Key.Enter && vm is not null)
            {
                e.Handled = true;
                await vm.BuscarAsync();
                Enfocar("Lista", null);
            }
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        Lista.AddHandler(KeyDownEvent, async (_, e) =>
        {
            if (e.Key == Key.Enter && vm is not null)
            {
                e.Handled = true;
                await vm.AbrirCommand.ExecuteAsync(null);
            }
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        Lista.DoubleTapped += async (_, _) =>
        {
            if (vm is not null)
            {
                await vm.AbrirCommand.ExecuteAsync(null);
            }
        };
        _ = new SeleccionFilas(Grilla, fila => vm?.QuitarRenglon((RenglonPlanilla)fila));
        Grilla.AddHandler(KeyDownEvent, AlPresionarEnGrilla, RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(KeyDownEvent, async (_, e) =>
        {
            if (e.Key == Key.Escape && vm is { Abierta: true })
            {
                e.Handled = true;
                if (vm.MostrarSeleccion)
                {
                    vm.CancelarSeleccion();
                    return;
                }

                await vm.VolverAsync();
            }
        }, RoutingStrategies.Tunnel);
        Seleccion.Confirmado += () => vm?.ElegirArticulo();
        AttachedToVisualTree += (_, _) =>
        {
            if (vm is { Abierta: true })
            {
                Enfocar("Preparado", vm.Renglones.FirstOrDefault());
            }
            else
            {
                Enfocar("Lista", null);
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

        vm = DataContext as PlanillaPedidosViewModel;
        if (vm is not null)
        {
            vm.FocoPedido += Enfocar;
        }
    }

    private async void AlPresionarEnGrilla(object? sender, KeyEventArgs e)
    {
        if (vm is null || e.Source is not Control origen)
        {
            return;
        }

        var celda = origen.GetSelfAndVisualAncestors().OfType<Control>()
            .FirstOrDefault(c => c is TextBox or NumericUpDown && c.Tag is string && c.FindAncestorOfType<NumericUpDown>() is null);
        if (celda?.DataContext is not RenglonPlanilla fila)
        {
            return;
        }

        if (e.Key == Key.Delete && e.KeyModifiers == KeyModifiers.Control)
        {
            e.Handled = true;
            vm.QuitarRenglon(fila);
            return;
        }

        if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }

        e.Handled = true;

        // Sin escribir nada, el primer Enter pone todo lo pendiente y el segundo lo confirma y baja.
        if (Equals(celda.Tag, "Preparado") && !Teclado.Editado(celda))
        {
            if (vm.PrepararPendiente(fila))
            {
                Dispatcher.UIThread.Post(() => Teclado.SeleccionarTodo(celda), DispatcherPriority.Background);
            }
            else
            {
                vm.ConfirmarPreparado(fila);
            }

            return;
        }

        if ((!Equals(celda.Tag, "Codigo") || fila.Cargado) && !Teclado.Confirma(celda))
        {
            return;
        }

        switch (celda.Tag)
        {
            case "Codigo":
                await vm.BuscarArticuloAsync(fila);
                break;
            case "Cantidad":
                vm.ConfirmarCantidad(fila);
                break;
            case "Preparado":
                vm.ConfirmarPreparado(fila);
                break;
            case "Bonificacion" or "Precio":
                Enfocar("Preparado", fila);
                break;
        }
    }

    private void Enfocar(string campo, RenglonPlanilla? fila)
    {
        if (fila is null)
        {
            if (campo == "Seleccion")
            {
                Seleccion.Enfocar();
            }

            if (campo == "Lista")
            {
                Dispatcher.UIThread.Post(() =>
                {
                    Lista.Focus();
                    (Lista.ContainerFromIndex(Math.Max(0, Lista.SelectedIndex)) as Control)?.Focus();
                });
            }

            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            var contenedor = Grilla.ContainerFromItem(fila);
            contenedor?.BringIntoView();
            var celda = contenedor?.GetVisualDescendants().OfType<Control>()
                .FirstOrDefault(c => c is TextBox or NumericUpDown && Equals(c.Tag, campo));
            if (campo != "Preparado")
            {
                Teclado.Enfocar(celda);
                return;
            }

            // El foco llega sin seleccionar: se escribe la cantidad, o Enter pone lo pendiente.
            Teclado.EnfocarSinSeleccionar(celda, resaltar: true);
        }, DispatcherPriority.Background);
    }
}
