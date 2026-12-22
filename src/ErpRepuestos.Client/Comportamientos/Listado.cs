using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace ErpRepuestos.Client.Comportamientos;

/// <summary>Lo que hacen todos los listados: abrir con doble clic o Enter, volver con Esc.</summary>
public static class Listado
{
    /// <summary>Doble clic o Enter sobre la fila elegida.</summary>
    public static void AlAbrir(Control lista, Func<Task> accion)
    {
        lista.DoubleTapped += async (_, e) =>
        {
            // El doble clic en un título ordena: no abre nada.
            if (e.Source is Control origen && lista is DataGrid && !EsFila(origen))
            {
                return;
            }

            await accion();
        };
        lista.AddHandler(InputElement.KeyDownEvent, async (_, e) =>
        {
            if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None)
            {
                e.Handled = true;
                await accion();
            }
        }, RoutingStrategies.Tunnel);
    }

    /// <summary>Enter en un campo de búsqueda.</summary>
    public static void AlEnter(Control campo, Func<Task> accion) =>
        campo.AddHandler(InputElement.KeyDownEvent, async (_, e) =>
        {
            if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None)
            {
                e.Handled = true;
                await accion();
            }
        }, RoutingStrategies.Bubble, handledEventsToo: true);

    /// <param name="accion">Devuelve false si no había nada que cerrar.</param>
    public static void AlEscape(Control pantalla, Func<bool> accion) =>
        pantalla.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Escape && accion())
            {
                e.Handled = true;
            }
        }, RoutingStrategies.Tunnel);

    private static bool EsFila(Control origen)
    {
        for (Control? c = origen; c is not null; c = c.Parent as Control ?? c.TemplatedParent as Control)
        {
            if (c is DataGridRow or DataGridCell)
            {
                return true;
            }

            if (c is DataGridColumnHeader)
            {
                return false;
            }
        }

        return false;
    }
}
