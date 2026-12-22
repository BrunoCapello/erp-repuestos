using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace ErpRepuestos.Client.Comportamientos;

/// <summary>
/// Carga con Enter, como en el sistema anterior. Se activa en un contenedor con <c>c:Teclado.EnterAvanza="True"</c>.
/// Al entrar a un campo se selecciona todo lo que tiene. En un campo de texto, el primer Enter selecciona todo
/// (si no lo estaba) y el segundo confirma y pasa al campo siguiente. En listas y casillas, Enter pasa directo.
/// Tab sigue funcionando igual. Un Enter que ya usó el campo (por ejemplo, buscar un código) no avanza.
/// </summary>
public static class Teclado
{
    public static readonly AttachedProperty<bool> EnterAvanzaProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("EnterAvanza", typeof(Teclado));

    static Teclado()
    {
        EnterAvanzaProperty.Changed.AddClassHandler<Control>((control, e) =>
        {
            if (e.NewValue is true)
            {
                control.AddHandler(InputElement.KeyDownEvent, AntesDelCombo, RoutingStrategies.Tunnel);
                control.AddHandler(InputElement.KeyDownEvent, AlPresionar, RoutingStrategies.Bubble);
                control.AddHandler(InputElement.GotFocusEvent, AlEntrar, RoutingStrategies.Bubble);
            }
            else
            {
                control.RemoveHandler(InputElement.KeyDownEvent, AntesDelCombo);
                control.RemoveHandler(InputElement.KeyDownEvent, AlPresionar);
                control.RemoveHandler(InputElement.GotFocusEvent, AlEntrar);
            }
        });
    }

    public static bool GetEnterAvanza(Control control) => control.GetValue(EnterAvanzaProperty);

    public static void SetEnterAvanza(Control control, bool valor) => control.SetValue(EnterAvanzaProperty, valor);

    /// <summary>Lleva el foco a un control y selecciona su texto (para usar desde las vistas).</summary>
    public static void Enfocar(Control? control)
    {
        if (control is null)
        {
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            var texto = TextoDe(control);
            (texto ?? control).Focus(NavigationMethod.Tab);
            if (texto is { AcceptsReturn: false })
            {
                texto.SelectAll();
            }
        });
    }

    /// <summary>
    /// El mismo doble Enter en un campo de fecha, que se queda con la tecla: el primero toma lo escrito (vale "15/12") y lo
    /// selecciona, el segundo sigue.
    /// </summary>
    public static void AlEnterEnFecha(CalendarDatePicker campo, Action seguir) =>
        campo.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None || campo.IsDropDownOpen)
            {
                return;
            }

            if (TodoSeleccionado(campo))
            {
                e.Handled = true;
                seguir();
            }
            else
            {
                Enfocar(campo); // el control toma la fecha y reescribe el texto
            }
        }, RoutingStrategies.Tunnel);

    /// <summary>Si no lo estaba, lo selecciona todo y devuelve false: es el primer Enter.</summary>
    public static bool TodoSeleccionado(Control campo)
    {
        if (TextoDe(campo) is not { } texto)
        {
            return true;
        }

        var largo = texto.Text?.Length ?? 0;
        if (largo == 0 || (Math.Min(texto.SelectionStart, texto.SelectionEnd) == 0 && Math.Max(texto.SelectionStart, texto.SelectionEnd) == largo))
        {
            return true;
        }

        texto.SelectAll();
        return false;
    }

    private static void AlEntrar(object? sender, FocusChangedEventArgs e)
    {
        // Con el mouse no se selecciona, para poder hacer clic en el medio del texto.
        if (e.NavigationMethod != NavigationMethod.Pointer && e.Source is TextBox { AcceptsReturn: false } texto)
        {
            Dispatcher.UIThread.Post(texto.SelectAll);
        }
    }

    /// <summary>Un combo cerrado usa Enter para desplegarse; acá Enter pasa al campo siguiente (para desplegar: F4 o Alt+abajo).</summary>
    private static void AntesDelCombo(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None && e.Source is ComboBox { IsDropDownOpen: false } combo)
        {
            Avanzar(combo, e);
        }
    }

    private static void Avanzar(Control origen, KeyEventArgs e)
    {
        if (TopLevel.GetTopLevel(origen)?.FocusManager is { } foco)
        {
            foco.TryMoveFocus(NavigationDirection.Next, new FindNextElementOptions());
            e.Handled = true;
        }
    }

    private static void AlPresionar(object? sender, KeyEventArgs e)
    {
        if (e.Handled || e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None || e.Source is not Control origen)
        {
            return;
        }

        if (origen.FindAncestorOfType<ComboBox>(includeSelf: true) is { IsDropDownOpen: true }
            || origen.FindAncestorOfType<AutoCompleteBox>(includeSelf: true) is { IsDropDownOpen: true })
        {
            return;
        }

        if (TextoDe(origen) is { } texto)
        {
            if (texto.AcceptsReturn)
            {
                return;
            }

            if (!TodoSeleccionado(texto))
            {
                e.Handled = true;
                return;
            }
        }

        Avanzar(origen, e);
    }

    private static TextBox? TextoDe(Control control) =>
        control as TextBox ?? control.FindAncestorOfType<TextBox>() ?? control.GetVisualDescendants().OfType<TextBox>().FirstOrDefault();
}
