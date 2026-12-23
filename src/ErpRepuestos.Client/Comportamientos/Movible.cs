using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace ErpRepuestos.Client.Comportamientos;

/// <summary>
/// Ventanas que se abren sobre una pantalla y se pueden correr arrastrándolas de cualquier parte libre (el título, un margen).
/// Los estilos lo activan en todo <c>Border.modal</c>. No salen del sistema y al volver a abrirse aparecen en su lugar.
/// </summary>
public static class Movible
{
    /// <summary>Lo que siempre queda a la vista, para poder volver a agarrarla.</summary>
    private const double AnchoVisible = 160, AltoVisible = 44;

    public static readonly AttachedProperty<bool> ActivoProperty =
        AvaloniaProperty.RegisterAttached<Border, bool>("Activo", typeof(Movible));

    private static readonly AttachedProperty<Arrastre?> ArrastreProperty =
        AvaloniaProperty.RegisterAttached<Border, Arrastre?>("Arrastre", typeof(Movible));

    static Movible() => ActivoProperty.Changed.AddClassHandler<Border>((ventana, e) =>
    {
        ventana.GetValue(ArrastreProperty)?.Desconectar();
        ventana.SetValue(ArrastreProperty, e.NewValue is true ? new Arrastre(ventana) : null);
    });

    public static bool GetActivo(Border ventana) => ventana.GetValue(ActivoProperty);

    public static void SetActivo(Border ventana, bool valor) => ventana.SetValue(ActivoProperty, valor);

    /// <summary>
    /// Hasta dónde se puede correr en un eje: del lado del comienzo (<paramref name="principio"/>) y del final del lugar que tiene.
    /// </summary>
    internal static double Limitar(double corrimiento, double principio, double largo, double lugar, double visible, bool sinPasarElBorde)
    {
        var minimo = sinPasarElBorde ? -principio : visible - largo - principio;
        var maximo = lugar - visible - principio;
        return Math.Clamp(corrimiento, Math.Min(minimo, 0), Math.Max(maximo, 0));
    }

    private sealed class Arrastre
    {
        private readonly Border ventana;
        private readonly TranslateTransform lugar = new();
        private readonly List<Visual> contenedores = [];
        private Point? desde;
        private Point inicio;

        public Arrastre(Border ventana)
        {
            this.ventana = ventana;
            ventana.RenderTransform = lugar;
            ventana.PointerPressed += AlApretar;
            ventana.PointerMoved += AlMover;
            ventana.PointerReleased += AlSoltar;
            ventana.PointerCaptureLost += AlPerder;
            ventana.AttachedToVisualTree += AlMostrar;
            ventana.DetachedFromVisualTree += AlSacar;
            Escuchar();
        }

        public void Desconectar()
        {
            ventana.PointerPressed -= AlApretar;
            ventana.PointerMoved -= AlMover;
            ventana.PointerReleased -= AlSoltar;
            ventana.PointerCaptureLost -= AlPerder;
            ventana.AttachedToVisualTree -= AlMostrar;
            ventana.DetachedFromVisualTree -= AlSacar;
            DejarDeEscuchar();
            ventana.RenderTransform = null;
        }

        private void AlMostrar(object? sender, VisualTreeAttachmentEventArgs e)
        {
            Acomodar();
            Escuchar();
        }

        private void AlSacar(object? sender, VisualTreeAttachmentEventArgs e) => DejarDeEscuchar();

        /// <summary>La esconde ella misma o el fondo gris que la contiene.</summary>
        private void Escuchar()
        {
            DejarDeEscuchar();
            contenedores.AddRange(ventana.GetSelfAndVisualAncestors().Take(4));
            contenedores.ForEach(c => c.PropertyChanged += AlCambiar);
        }

        private void DejarDeEscuchar()
        {
            contenedores.ForEach(c => c.PropertyChanged -= AlCambiar);
            contenedores.Clear();
        }

        private void AlCambiar(object? sender, AvaloniaPropertyChangedEventArgs e)
        {
            if (e.Property == Visual.IsVisibleProperty)
            {
                Acomodar();
            }
        }

        private void Acomodar()
        {
            desde = null;
            lugar.X = lugar.Y = 0;
        }

        private void AlApretar(object? sender, PointerPressedEventArgs e)
        {
            if (!e.Handled && e.GetCurrentPoint(ventana).Properties.IsLeftButtonPressed && EsLibre(e.Source))
            {
                desde = e.GetPosition(ventana.GetVisualParent());
                inicio = new Point(lugar.X, lugar.Y);
                e.Pointer.Capture(ventana);
                e.Handled = true;
            }
        }

        private void AlMover(object? sender, PointerEventArgs e)
        {
            if (desde is not { } origen || ventana.GetVisualParent() is not { } padre)
            {
                // La flecha de mover en la franja del título avisa que se puede agarrar.
                ventana.Cursor = e.GetPosition(ventana).Y <= AltoVisible && EsLibre(e.Source) ? new Cursor(StandardCursorType.SizeAll) : null;
                return;
            }

            var recorrido = e.GetPosition(padre) - origen;
            var caja = ventana.Bounds;
            lugar.X = Limitar(inicio.X + recorrido.X, caja.X, caja.Width, padre.Bounds.Width, AnchoVisible, sinPasarElBorde: false);
            lugar.Y = Limitar(inicio.Y + recorrido.Y, caja.Y, caja.Height, padre.Bounds.Height, AltoVisible, sinPasarElBorde: true);
        }

        private void AlSoltar(object? sender, PointerReleasedEventArgs e)
        {
            if (desde is not null)
            {
                desde = null;
                e.Pointer.Capture(null);
            }
        }

        private void AlPerder(object? sender, PointerCaptureLostEventArgs e) => desde = null;

        /// <summary>Un campo, un botón o una lista usan el mouse para lo suyo.</summary>
        private bool EsLibre(object? origen)
        {
            foreach (var v in (origen as Visual)?.GetSelfAndVisualAncestors() ?? [])
            {
                if (v == ventana)
                {
                    return true;
                }

                if (v is ScrollBar or GridSplitter or ListBox or DataGrid or Thumb or InputElement { Focusable: true } and not ScrollViewer)
                {
                    return false;
                }
            }

            return false;
        }
    }
}
