using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ErpRepuestos.Client.Comportamientos;
using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Client.Vistas;

public partial class VistaBancoCheque : UserControl
{
    public VistaBancoCheque()
    {
        InitializeComponent();

        // El primer Enter completa lo que se empezó a escribir ("gal", "7"); el segundo pasa al campo siguiente.
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && (e.Source as Control)?.FindAncestorOfType<AutoCompleteBox>(includeSelf: true) is { } campo)
            {
                e.Handled = Completar(campo);
                campo.IsDropDownOpen = false;
                if (e.Handled)
                {
                    Teclado.SeleccionarTodo(campo);
                }
            }
        }, RoutingStrategies.Tunnel);

        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Tab && (e.Source as Control)?.FindAncestorOfType<AutoCompleteBox>(includeSelf: true) is { } campo)
            {
                Completar(campo);
                campo.IsDropDownOpen = false;
            }
        }, RoutingStrategies.Tunnel);

        // Al salir con Tab o con el mouse, también.
        AddHandler(LostFocusEvent, (_, e) =>
        {
            if ((e.Source as Control)?.FindAncestorOfType<AutoCompleteBox>(includeSelf: true) is { IsDropDownOpen: false } campo)
            {
                Completar(campo);
            }
        });
    }

    /// <returns>false si no había nada para completar: ya estaba, está vacío o no coincide con ninguna opción.</returns>
    private bool Completar(AutoCompleteBox campo)
    {
        if ((DataContext as BancoChequeViewModel)?.Sugerir(Equals(campo.Tag, "Sucursal"), campo.Text) is not { } opcion || (opcion == campo.Text && !campo.IsDropDownOpen))
        {
            return false;
        }

        campo.Text = opcion;
        return true;
    }
}
