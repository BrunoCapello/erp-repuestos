using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace ErpRepuestos.Client.Comportamientos;

/// <summary>Grillas que se cargan directo en el renglón: cada celda editable lleva el nombre del campo en su Tag.</summary>
public static class CeldasGrilla
{
    /// <summary>La celda donde se apretó la tecla, con su fila.</summary>
    public static (Control Celda, TFila Fila)? De<TFila>(object? origen)
        where TFila : class =>
        (origen as Control)?.GetSelfAndVisualAncestors().OfType<Control>()
            .FirstOrDefault(c => c is TextBox or NumericUpDown && c is { Tag: string, DataContext: TFila } && c.FindAncestorOfType<NumericUpDown>() is null) is { } celda
            ? (celda, (TFila)celda.DataContext!)
            : null;

    public static void Enfocar(ItemsControl grilla, object fila, string campo) =>
        // El renglón nuevo todavía no tiene su contenedor: se espera a que la grilla lo arme.
        Dispatcher.UIThread.Post(() =>
        {
            var contenedor = grilla.ContainerFromItem(fila);
            contenedor?.BringIntoView();
            Teclado.Enfocar(contenedor?.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c is TextBox or NumericUpDown && Equals(c.Tag, campo)));
        }, DispatcherPriority.Background);

    /// <summary>Lleva el foco a una lista recién desplegada.</summary>
    public static void EnfocarLista(ListBox lista) => Dispatcher.UIThread.Post(() =>
    {
        lista.Focus();
        (lista.ContainerFromIndex(Math.Max(0, lista.SelectedIndex)) as Control)?.Focus();
    }, DispatcherPriority.Background);
}
