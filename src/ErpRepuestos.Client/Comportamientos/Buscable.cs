using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace ErpRepuestos.Client.Comportamientos;

/// <summary>
/// Buscar escribiendo en cualquier lista desplegable. Los estilos lo activan en todos los ComboBox y AutoCompleteBox.
/// Con una letra quedan los que empiezan así; con más, los que contienen todo lo escrito. Queda marcado el primero:
/// Enter lo elige, las flechas se mueven entre los que quedaron, Retroceso corrige y Escape sale sin cambiar nada.
/// </summary>
public static class Buscable
{
    public static readonly AttachedProperty<bool> ActivoProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("Activo", typeof(Buscable));

    /// <summary>Lo que se está buscando en ese combo, mientras está desplegado.</summary>
    private static readonly AttachedProperty<Busqueda?> BusquedaProperty =
        AvaloniaProperty.RegisterAttached<ComboBox, Busqueda?>("Busqueda", typeof(Buscable));

    static Buscable()
    {
        ActivoProperty.Changed.AddClassHandler<ComboBox>((combo, e) =>
        {
            combo.RemoveHandler(InputElement.TextInputEvent, AlEscribir);
            combo.RemoveHandler(InputElement.KeyDownEvent, AlPresionar);
            combo.DropDownClosed -= AlCerrar;
            if (e.NewValue is true)
            {
                combo.AddHandler(InputElement.TextInputEvent, AlEscribir, RoutingStrategies.Tunnel);
                combo.AddHandler(InputElement.KeyDownEvent, AlPresionar, RoutingStrategies.Tunnel);
                combo.DropDownClosed += AlCerrar;
            }
        });
        ActivoProperty.Changed.AddClassHandler<AutoCompleteBox>((campo, e) =>
        {
            campo.AttachedToVisualTree -= AlMostrarCampo;
            if (e.NewValue is true)
            {
                campo.AttachedToVisualTree += AlMostrarCampo;
                Filtrar(campo);
            }
        });
    }

    public static bool GetActivo(Control control) => control.GetValue(ActivoProperty);

    public static void SetActivo(Control control, bool valor) => control.SetValue(ActivoProperty, valor);

    /// <summary>Todas las palabras buscadas están en el texto, sin mirar mayúsculas ni acentos. Una sola letra tiene que ser la inicial.</summary>
    public static bool Coincide(string? buscado, string? texto)
    {
        var b = Simplificar(buscado);
        var t = Simplificar(texto);
        return b.Length switch
        {
            0 => true,
            1 => t.StartsWith(b, StringComparison.Ordinal),
            _ => b.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(p => t.Contains(p, StringComparison.Ordinal)),
        };
    }

    /// <summary>El que conviene dejar marcado: el que empieza con lo buscado; si no hay, el primero que coincide. -1: ninguno.</summary>
    public static int Mejor(string buscado, IReadOnlyList<string> textos)
    {
        var b = Simplificar(buscado);
        var primero = -1;
        for (var i = 0; i < textos.Count; i++)
        {
            if (!Coincide(buscado, textos[i]))
            {
                continue;
            }

            if (Simplificar(textos[i]).StartsWith(b, StringComparison.Ordinal))
            {
                return i;
            }

            primero = primero < 0 ? i : primero;
        }

        return primero;
    }

    private static string Simplificar(string? texto)
    {
        var salida = new StringBuilder();
        foreach (var c in (texto ?? "").Trim().Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                salida.Append(char.ToLowerInvariant(c));
            }
        }

        return salida.ToString();
    }

    private static void AlMostrarCampo(object? sender, VisualTreeAttachmentEventArgs e) => Filtrar((AutoCompleteBox)sender!);

    private static void Filtrar(AutoCompleteBox campo)
    {
        if (campo.ItemFilter is null)
        {
            campo.TextFilter = Coincide;
        }
    }

    private static void AlEscribir(object? sender, TextInputEventArgs e)
    {
        if (sender is ComboBox { IsEditable: false, IsEffectivelyEnabled: true } combo && e.Text is { Length: > 0 } texto && !char.IsControl(texto[0]))
        {
            e.Handled = true;
            Agregar(combo, texto);
        }
    }

    private static void Agregar(ComboBox combo, string texto)
    {
        var busqueda = combo.GetValue(BusquedaProperty);
        if (busqueda is null)
        {
            if (string.IsNullOrWhiteSpace(texto))
            {
                return;
            }

            busqueda = new Busqueda(combo);
            combo.SetValue(BusquedaProperty, busqueda);
        }

        busqueda.Texto += texto;
        combo.IsDropDownOpen = true;
        busqueda.Aplicar();
    }

    private static void AlPresionar(object? sender, KeyEventArgs e)
    {
        if (sender is not ComboBox combo || combo.GetValue(BusquedaProperty) is not { } busqueda)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Space: // si no, elegiría el marcado
                Agregar(combo, " ");
                break;
            case Key.Back:
                busqueda.Texto = busqueda.Texto[..^1];
                if (busqueda.Texto.Length == 0)
                {
                    busqueda.Terminar();
                    combo.ClearValue(BusquedaProperty);
                }
                else
                {
                    busqueda.Aplicar();
                }

                break;
            case Key.Down or Key.Up:
                busqueda.Mover(e.Key == Key.Down ? 1 : -1);
                break;
            case Key.Enter or Key.Tab:
                busqueda.Elegir();
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private static void AlCerrar(object? sender, EventArgs e)
    {
        if (sender is ComboBox combo && combo.GetValue(BusquedaProperty) is { } busqueda)
        {
            busqueda.Terminar();
            combo.ClearValue(BusquedaProperty);
        }
    }

    /// <summary>
    /// Esconde los renglones que no coinciden, sin tocar la lista de la pantalla ni lo elegido hasta que se confirma.
    /// Compara contra lo que cada renglón muestra, así sirve para cualquier plantilla.
    /// </summary>
    private sealed class Busqueda(ComboBox combo)
    {
        private readonly TextBlock escrito = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        private Border? caja;
        private Dictionary<Control, string>? textos;

        public string Texto { get; set; } = "";

        public void Aplicar()
        {
            MostrarEscrito();

            // Recién desplegada, la lista todavía no dibujó sus renglones.
            Dispatcher.UIThread.Post(Marcar, DispatcherPriority.Loaded);
        }

        private List<Control> Renglones() =>
            [.. Enumerable.Range(0, combo.ItemCount).Select(combo.ContainerFromIndex).OfType<Control>()];

        private void Marcar()
        {
            if (combo.GetValue(BusquedaProperty) != this || !combo.IsDropDownOpen)
            {
                return;
            }

            var renglones = Renglones();
            textos ??= renglones.ToDictionary(r => r, TextoDe);
            var descripciones = renglones.Select(r => textos.GetValueOrDefault(r) ?? "").ToList();
            for (var i = 0; i < renglones.Count; i++)
            {
                renglones[i].IsVisible = Coincide(Texto, descripciones[i]);
            }

            var mejor = Mejor(Texto, descripciones);
            escrito.Foreground = mejor < 0 ? Brushes.Firebrick : Brushes.Black;
            if (mejor >= 0)
            {
                Dispatcher.UIThread.Post(() => Marcar(renglones[mejor]), DispatcherPriority.Loaded);
            }
        }

        private static void Marcar(Control renglon)
        {
            renglon.Focus(NavigationMethod.Directional);
            renglon.BringIntoView();
        }

        private Control? Marcado(IEnumerable<Control> visibles)
        {
            var foco = TopLevel.GetTopLevel(combo)?.FocusManager?.GetFocusedElement();
            return visibles.FirstOrDefault(r => r == foco || r.IsKeyboardFocusWithin);
        }

        public void Mover(int pasos)
        {
            var visibles = Renglones().Where(r => r.IsVisible).ToList();
            if (visibles.Count > 0)
            {
                var actual = Marcado(visibles) is { } r ? visibles.IndexOf(r) : -1;
                Marcar(visibles[Math.Clamp(actual + pasos, 0, visibles.Count - 1)]);
            }
        }

        public void Elegir()
        {
            var visibles = Renglones().Where(r => r.IsVisible && Coincide(Texto, textos?.GetValueOrDefault(r) ?? TextoDe(r))).ToList();
            if ((Marcado(visibles) ?? visibles.FirstOrDefault()) is not { } elegido)
            {
                return; // nada coincide: queda desplegado para corregir
            }

            combo.SelectedIndex = combo.IndexFromContainer(elegido);
            combo.IsDropDownOpen = false;
            combo.Focus(NavigationMethod.Directional);
        }

        public void Terminar()
        {
            Renglones().ForEach(r => r.IsVisible = true);
            if (caja is not null)
            {
                AdornerLayer.GetAdornerLayer(combo)?.Children.Remove(caja);
                caja = null;
            }
        }

        /// <summary>Lo que se va escribiendo, en el lugar donde el combo muestra lo elegido.</summary>
        private void MostrarEscrito()
        {
            escrito.Inlines = [new Run(Texto), new Run("|") { Foreground = Brushes.Gray }];
            if (caja is null && AdornerLayer.GetAdornerLayer(combo) is { } capa)
            {
                caja = new Border
                {
                    Background = Brushes.White,
                    CornerRadius = combo.CornerRadius,
                    Margin = new Thickness(2, 2, 32, 2),
                    Padding = new Thickness(10, 0, 0, 0),
                    IsHitTestVisible = false,
                    Child = escrito,
                };
                AdornerLayer.SetAdornedElement(caja, combo);
                capa.Children.Add(caja);
            }
        }

        private static string TextoDe(Control renglon)
        {
            var partes = renglon.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Inlines is { Count: > 0 } i ? i.Text : t.Text);
            var texto = string.Join(' ', partes.Where(p => !string.IsNullOrWhiteSpace(p)));
            return texto.Length > 0 ? texto : (renglon as ContentControl)?.Content?.ToString() ?? "";
        }
    }
}
