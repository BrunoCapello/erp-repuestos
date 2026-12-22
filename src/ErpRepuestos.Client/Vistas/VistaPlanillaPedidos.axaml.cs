using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ErpRepuestos.Client.Comportamientos;
using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Client.Vistas;

/// <summary>
/// Teclado de la planilla de notas de pedido. En Preparado y Cantidad, el primer Enter selecciona lo escrito y el
/// segundo confirma y pasa al campo siguiente; en el código, un Enter busca el artículo (código, código de origen o descripción).
/// </summary>
public partial class VistaPlanillaPedidos : UserControl
{
    private PlanillaPedidosViewModel? vm;

    /// <summary>La celda donde ya se dio el primer Enter: lo que se escriba después se confirma con el segundo.</summary>
    private TextBox? conPrimerEnter;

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
        Grilla.AddHandler(LostFocusEvent, (_, _) => conPrimerEnter = null, RoutingStrategies.Bubble, handledEventsToo: true);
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
        AttachedToVisualTree += (_, _) => Enfocar("Lista", null);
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

        if (e.Key is Key.Up or Key.Down && e.KeyModifiers == KeyModifiers.None)
        {
            e.Handled = true;
            var indice = vm.Renglones.IndexOf(fila) + (e.Key == Key.Up ? -1 : 1);
            if (indice >= 0 && indice < vm.Renglones.Count)
            {
                var destino = vm.Renglones[indice];
                Enfocar(destino.Cargado ? (string)celda.Tag! : "Codigo", destino);
            }

            return;
        }

        if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }

        e.Handled = true;
        if ((string)celda.Tag! != "Codigo" && origen.FindAncestorOfType<TextBox>(includeSelf: true) is { } texto
            && texto != conPrimerEnter && !TodoSeleccionado(texto))
        {
            conPrimerEnter = texto;
            texto.SelectAll(); // primer Enter: selecciona
            return;
        }

        conPrimerEnter = null;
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

    private static bool TodoSeleccionado(TextBox texto)
    {
        var largo = texto.Text?.Length ?? 0;
        return largo == 0 || (Math.Min(texto.SelectionStart, texto.SelectionEnd) == 0
            && Math.Max(texto.SelectionStart, texto.SelectionEnd) == largo);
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

            // Preparado, como en el sistema anterior: el foco llega sin seleccionar; el primer Enter selecciona,
            // se escribe la cantidad y el segundo Enter confirma.
            celda?.Focus(NavigationMethod.Tab);
            if (celda?.GetVisualDescendants().OfType<TextBox>().FirstOrDefault() is { } texto)
            {
                Dispatcher.UIThread.Post(() => texto.SelectionStart = texto.SelectionEnd = texto.Text?.Length ?? 0);
            }
        }, DispatcherPriority.Background);
    }
}
