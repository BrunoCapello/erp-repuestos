using System.ComponentModel;
using Avalonia.Controls;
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
                    Teclado.TodoSeleccionado(campo);
                }
            }
        }, RoutingStrategies.Tunnel);

        // Si se sale con Tab o con el mouse, también: "merc" a medias no es ninguna cuenta.
        Lista.AddHandler(LostFocusEvent, (_, e) =>
        {
            if ((e.Source as Control)?.FindAncestorOfType<AutoCompleteBox>(includeSelf: true) is { IsDropDownOpen: false, DataContext: RenglonMedio { EsTransferencia: true } or RenglonMedio { EsTarjeta: true } } campo)
            {
                Completar(campo);
            }
        });

        // Va antes que el monto: con el campo vacío, Enter carga lo que falta.
        Lista.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && DataContext is MediosPagoViewModel vm
                && (e.Source as Control)?.FindAncestorOfType<NumericUpDown>(includeSelf: true) is { Tag: "Monto", DataContext: RenglonMedio renglon })
            {
                e.Handled = vm.Enter(renglon);
            }
        }, RoutingStrategies.Tunnel);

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
