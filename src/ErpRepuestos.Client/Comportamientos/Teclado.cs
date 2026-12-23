using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace ErpRepuestos.Client.Comportamientos;

/// <summary>
/// Carga con Enter, como en el sistema anterior. Se activa en un contenedor con <c>c:Teclado.EnterAvanza="True"</c>.
/// Al entrar a un campo se selecciona todo lo que tiene. Si se escribió algo, un solo Enter confirma y pasa al campo
/// siguiente. Si no se tocó y no está seleccionado (se llegó con un clic), Enter selecciona todo, para reemplazarlo.
/// En listas y casillas, Enter pasa directo.
/// Tab sigue funcionando igual. Un Enter que ya usó el campo (por ejemplo, buscar un código) no avanza.
/// </summary>
public static class Teclado
{
    public static readonly AttachedProperty<bool> EnterAvanzaProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("EnterAvanza", typeof(Teclado));

    /// <summary>Se escribió o se borró algo desde que el campo tomó el foco.</summary>
    private static readonly AttachedProperty<bool> EditadoProperty =
        AvaloniaProperty.RegisterAttached<TextBox, bool>("Editado", typeof(Teclado));

    /// <summary>Clase de estilo del campo al que se llegó con las flechas: solo se ve pintada la fila.</summary>
    private const string Quieto = "quieto";

    /// <summary>Se llegó sin seleccionar: lo primero que se escriba reemplaza lo que hay.</summary>
    private static readonly AttachedProperty<bool> ReemplazaProperty =
        AvaloniaProperty.RegisterAttached<TextBox, bool>("Reemplaza", typeof(Teclado));

    static Teclado()
    {
        InputElement.LostFocusEvent.AddClassHandler<TextBox>((t, _) => Despertar(t), handledEventsToo: true);
        InputElement.PointerPressedEvent.AddClassHandler<TextBox>((t, _) => Despertar(t), RoutingStrategies.Tunnel, handledEventsToo: true);
        InputElement.TextInputEvent.AddClassHandler<TextBox>((t, _) =>
        {
            if (t.GetValue(ReemplazaProperty) && !t.IsReadOnly)
            {
                t.SelectAll();
            }

            Despertar(t);
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        InputElement.GotFocusEvent.AddClassHandler<TextBox>((t, _) => t.SetValue(EditadoProperty, false), handledEventsToo: true);
        InputElement.TextInputEvent.AddClassHandler<TextBox>((t, _) => t.SetValue(EditadoProperty, true), RoutingStrategies.Tunnel, handledEventsToo: true);
        TextBox.PastingFromClipboardEvent.AddClassHandler<TextBox>((t, _) => t.SetValue(EditadoProperty, true), handledEventsToo: true);
        InputElement.KeyDownEvent.AddClassHandler<TextBox>((t, e) =>
        {
            if (e.Key is Key.Back or Key.Delete)
            {
                t.SetValue(EditadoProperty, true);
            }

            if (e.Key is Key.Back or Key.Delete or Key.Left or Key.Right or Key.Home or Key.End)
            {
                Despertar(t);
            }
        }, RoutingStrategies.Tunnel, handledEventsToo: true);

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
    /// Lleva el foco sin seleccionar nada. Lo que se escriba reemplaza lo que hay; Enter lo selecciona.
    /// </summary>
    /// <param name="resaltar">false al moverse con las flechas: el campo no se marca, solo la fila.</param>
    public static void EnfocarSinSeleccionar(Control? control, bool resaltar)
    {
        if (control is null || TextoDe(control) is not { } texto)
        {
            return;
        }

        texto.Focus();
        if (!resaltar)
        {
            control.Classes.Add(Quieto);
            texto.Classes.Add(Quieto);
        }

        Dispatcher.UIThread.Post(() =>
        {
            if (texto.IsFocused)
            {
                texto.SelectionStart = texto.SelectionEnd = texto.CaretIndex = texto.Text?.Length ?? 0;
                texto.SetValue(ReemplazaProperty, true);
            }
        });
    }

    /// <summary>Se llegó con las flechas o con un clic y todavía no se tocó.</summary>
    public static bool SinEditar(TextBox texto) => texto.Classes.Contains(Quieto);

    private static void Despertar(TextBox texto)
    {
        texto.SetValue(ReemplazaProperty, false);
        if (texto.Classes.Remove(Quieto))
        {
            texto.FindAncestorOfType<NumericUpDown>()?.Classes.Remove(Quieto);
        }
    }

    /// <summary>
    /// Lo mismo en un campo de fecha, que se queda con la tecla: Enter toma lo escrito (vale "15/12") y sigue; si no es una
    /// fecha, se queda en el campo.
    /// </summary>
    public static void AlEnterEnFecha(CalendarDatePicker campo, Action seguir)
    {
        var invalida = false;
        campo.DateValidationError += (_, _) => invalida = true;
        campo.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None || campo.IsDropDownOpen)
            {
                return;
            }

            if (Editado(campo))
            {
                // Primero el control toma la fecha y reescribe el texto; después se decide.
                invalida = false;
                Dispatcher.UIThread.Post(() =>
                {
                    if (invalida)
                    {
                        Enfocar(campo);
                    }
                    else
                    {
                        seguir();
                    }
                });
            }
            else
            {
                e.Handled = true;
                if (Confirma(campo))
                {
                    seguir();
                }
            }
        }, RoutingStrategies.Tunnel);
    }

    /// <summary>
    /// Izquierda o derecha en la punta del texto (o con todo seleccionado, como queda después de un Enter): -1 o 1, para pasar al
    /// campo de al lado. Null: la flecha mueve el cursor adentro del texto.
    /// </summary>
    public static int? EnElBorde(Control campo, Key tecla)
    {
        if (tecla is not (Key.Left or Key.Right))
        {
            return null;
        }

        if (TextoDe(campo) is not { } texto || SinEditar(texto) || !texto.IsEffectivelyEnabled)
        {
            return tecla == Key.Left ? -1 : 1;
        }

        if (campo.FindAncestorOfType<AutoCompleteBox>(includeSelf: true) is { IsDropDownOpen: true } && texto.Text is { Length: > 0 } && texto.SelectionStart == texto.SelectionEnd)
        {
            return null;
        }

        var (desde, hasta, largo) = (Math.Min(texto.SelectionStart, texto.SelectionEnd), Math.Max(texto.SelectionStart, texto.SelectionEnd), texto.Text?.Length ?? 0);
        var todo = desde == 0 && hasta == largo;
        return tecla == Key.Left && (todo || hasta == 0) ? -1 : tecla == Key.Right && (todo || desde == largo) ? 1 : null;
    }

    /// <summary>Se escribió o borró algo desde que se entró al campo.</summary>
    public static bool Editado(Control campo) => TextoDe(campo)?.GetValue(EditadoProperty) == true;

    /// <summary>
    /// Qué hace Enter en un campo: true si confirma y sigue (se escribió algo, está vacío o ya estaba todo seleccionado);
    /// si no, selecciona todo y devuelve false.
    /// </summary>
    public static bool Confirma(Control campo) => Editado(campo) || SeleccionarTodo(campo);

    /// <summary>Si se acaba de escribir, lo da por tomado, lo selecciona y devuelve true.</summary>
    public static bool Tomar(Control campo)
    {
        if (!Editado(campo) || TextoDe(campo) is not { } texto)
        {
            return false;
        }

        texto.SetValue(EditadoProperty, false);
        texto.SelectAll();
        return true;
    }

    /// <summary>Selecciona todo. Devuelve true si no había nada que seleccionar o ya estaba.</summary>
    public static bool SeleccionarTodo(Control campo)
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

        Despertar(texto);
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

            if (!Confirma(texto))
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
