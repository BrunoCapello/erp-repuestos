using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ErpRepuestos.Client.Comportamientos;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Client.Vistas;

public partial class VistaMediosPago : UserControl
{
    /// <summary>Filtra lo que se despliega igual que Enter: "debito" encuentra "Débito".</summary>
    public static AutoCompleteFilterPredicate<object?> Coincide { get; } = (texto, opcion) => Sugerencias.Contiene(opcion as string, texto);

    public VistaMediosPago()
    {
        InitializeComponent();

        // En un campo con opciones, el primer Enter completa lo que se empezó a escribir; el segundo pasa al siguiente.
        Lista.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && (e.Source as Control)?.FindAncestorOfType<AutoCompleteBox>(includeSelf: true) is { DataContext: RenglonMedio } campo)
            {
                e.Handled = Completar(campo);
                campo.IsDropDownOpen = false;
                if (e.Handled)
                {
                    Teclado.SeleccionarTodo(campo);
                }
            }
        }, RoutingStrategies.Tunnel);

        // Si se sale con Tab o con el mouse, también: "merc" a medias no es ninguna cuenta.
        Lista.AddHandler(LostFocusEvent, (_, e) =>
        {
            if ((e.Source as Control)?.FindAncestorOfType<AutoCompleteBox>(includeSelf: true) is { IsDropDownOpen: false, DataContext: RenglonMedio { EsTransferencia: true } or RenglonMedio { EsTarjeta: true } } campo)
            {
                Completar(campo);
                (DataContext as MediosPagoViewModel)?.ControlarCuenta((RenglonMedio)campo.DataContext!);
            }
        });

        // Va antes que el monto: con el campo vacío, Enter carga lo que falta; el segundo Enter cierra.
        Lista.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && DataContext is MediosPagoViewModel vm
                && (e.Source as Control)?.FindAncestorOfType<NumericUpDown>(includeSelf: true) is { Tag: "Monto", DataContext: RenglonMedio renglon } monto)
            {
                // Un importe recién escrito que completa el total también lleva dos: uno lo toma y el otro cierra.
                e.Handled = (vm.Cubierto && Teclado.Tomar(monto)) || vm.Enter(renglon) || PasarAlSiguiente(renglon);
            }
        }, RoutingStrategies.Tunnel);

        Lista.AddHandler(KeyDownEvent, AlMoverse, RoutingStrategies.Tunnel);

        // "…" abre los datos del cheque: se corren a la vista y se empieza por el primero.
        Lista.AddHandler(Button.ClickEvent, (_, e) =>
        {
            if (e.Source is ToggleButton { Tag: "MasDatos", IsChecked: true, DataContext: RenglonMedio renglon })
            {
                Dispatcher.UIThread.Post(() =>
                {
                    var panel = Lista.ContainerFromItem(renglon)?.GetVisualDescendants().OfType<Border>().FirstOrDefault(b => Equals(b.Tag, "PanelDatos"));
                    panel?.BringIntoView();
                    Teclado.Enfocar(panel?.GetVisualDescendants().OfType<TextBox>().FirstOrDefault());
                }, DispatcherPriority.Background);
            }
        });

        // La lista de cheques: flechas para moverse, espacio tilda, Enter acepta.
        ListaCartera.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (DataContext is not MediosPagoViewModel vm || (e.Source as Control)?.FindAncestorOfType<CheckBox>(includeSelf: true) is not { } actual)
            {
                return;
            }

            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                vm.AceptarCartera();
                EnfocarPrimero();
            }
            else if (e.Key is Key.Down or Key.Up)
            {
                e.Handled = true;
                var todos = ListaCartera.GetVisualDescendants().OfType<CheckBox>().ToList();
                var destino = todos.IndexOf(actual) + (e.Key == Key.Down ? 1 : -1);
                todos.ElementAtOrDefault(destino)?.Focus(NavigationMethod.Directional);
            }
        }, RoutingStrategies.Tunnel);
    }

    /// <summary>
    /// Tab y Enter saltean el medio que no se usa: desde un primer campo vacío (tarjeta, banco) van al medio siguiente, y si se
    /// escribió algo, a los demás datos del mismo. Las flechas vuelven al campo de al lado o al monto de arriba o de abajo.
    /// </summary>
    private void AlMoverse(object? sender, KeyEventArgs e)
    {
        if (e.Handled || e.KeyModifiers != KeyModifiers.None || e.Source is not Control { DataContext: not null } origen || RenglonDe(origen) is not { } renglon)
        {
            return;
        }

        var campos = Campos(renglon);
        var actual = campos.FindIndex(c => c == origen || c.IsVisualAncestorOf(origen));
        if (actual < 0)
        {
            return;
        }

        if (e.Key is Key.Tab or Key.Enter)
        {
            var saltea = actual == 0 && (renglon.EsTarjeta || renglon.EsTransferencia || renglon.EsCheque) && origen is TextBox { Text: null or "" };
            if (e.Key == Key.Tab && origen.FindAncestorOfType<AutoCompleteBox>() is { } lista && lista.DataContext is RenglonMedio)
            {
                Completar(lista);
                lista.IsDropDownOpen = false;
            }

            // Enter en el monto ya lo resolvió antes; el último campo con Tab también pasa al medio siguiente.
            e.Handled = (saltea || (e.Key == Key.Tab && actual == campos.Count - 1)) && PasarAlSiguiente(renglon);
        }
        else if (e.Key is Key.Up or Key.Down && Equals(campos[actual].Tag, "Monto"))
        {
            e.Handled = true;
            var montos = Lista.GetVisualDescendants().OfType<NumericUpDown>().Where(n => Equals(n.Tag, "Monto") && n is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true }).ToList();
            Teclado.Enfocar(montos.ElementAtOrDefault(montos.IndexOf((NumericUpDown)campos[actual]) + (e.Key == Key.Down ? 1 : -1)));
        }
        else if (Teclado.EnElBorde(origen, e.Key) is { } paso && campos.ElementAtOrDefault(actual + paso) is { } vecino)
        {
            e.Handled = true;
            Teclado.Enfocar(vecino);
        }
    }

    private RenglonMedio? RenglonDe(Control origen) =>
        Lista.ItemsView.OfType<RenglonMedio>().FirstOrDefault(r => Lista.ContainerFromItem(r)?.IsVisualAncestorOf(origen) == true);

    /// <summary>Los campos de un medio, en el orden en que se cargan.</summary>
    private List<Control> Campos(RenglonMedio renglon) => Lista.ContainerFromItem(renglon)?.GetVisualDescendants().OfType<Control>()
        .Where(c => c is NumericUpDown or AutoCompleteBox or CalendarDatePicker or ComboBox or CheckBox || (c is TextBox && c.TemplatedParent is null) || (c is Button { IsTabStop: true } && c.TemplatedParent is null))
        .Where(c => c is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true }).ToList() ?? [];

    /// <summary>El primer campo del medio que viene. En el último no hay: sigue el botón de cerrar.</summary>
    private bool PasarAlSiguiente(RenglonMedio renglon)
    {
        var campo = Lista.ItemsView.OfType<RenglonMedio>().SkipWhile(r => r != renglon).Skip(1).Select(r => Campos(r).FirstOrDefault()).FirstOrDefault(c => c is not null);
        if (campo is null)
        {
            return false;
        }

        if (campo is ComboBox or Button)
        {
            campo.Focus(NavigationMethod.Tab);
        }
        else
        {
            Teclado.Enfocar(campo);
        }

        return true;
    }

    /// <returns>false si no había nada para completar: ya estaba, está vacío o no coincide con ninguna opción.</returns>
    private bool Completar(AutoCompleteBox campo)
    {
        if (campo.DataContext is not RenglonMedio renglon || (DataContext as MediosPagoViewModel)?.Sugerir(renglon, campo.Text) is not { } opcion
            || (opcion == campo.Text && !campo.IsDropDownOpen))
        {
            return false;
        }

        campo.Text = opcion;
        return true;
    }

    private MediosPagoViewModel? anterior;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (anterior is not null)
        {
            anterior.PropertyChanged -= AlCambiar;
        }

        anterior = DataContext as MediosPagoViewModel;
        if (anterior is not null)
        {
            anterior.PropertyChanged += AlCambiar;
        }
    }

    private void AlCambiar(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MediosPagoViewModel.MostrarCartera) && anterior is { MostrarCartera: true })
        {
            Dispatcher.UIThread.Post(() => ListaCartera.GetVisualDescendants().OfType<CheckBox>().FirstOrDefault()?.Focus(NavigationMethod.Directional), DispatcherPriority.Background);
        }
    }

    /// <summary>Lleva el foco al primer monto (efectivo).</summary>
    public void EnfocarPrimero() => Dispatcher.UIThread.Post(
        () => Teclado.Enfocar(Lista.GetVisualDescendants().OfType<NumericUpDown>().FirstOrDefault(n => Equals(n.Tag, "Monto"))), DispatcherPriority.Background);
}
