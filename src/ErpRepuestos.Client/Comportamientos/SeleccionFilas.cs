using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Client.Comportamientos;

/// <summary>
/// Selección de renglones en las grillas que se cargan directo en la celda.
/// Un clic elige la línea (un segundo clic en el mismo campo lo edita), Ctrl suma o saca, Mayús o arrastrar eligen varias
/// y las flechas pasan de una a otra o al campo de al lado. Supr borra las elegidas. Con el botón derecho: eliminar y copiar.
/// </summary>
public sealed class SeleccionFilas
{
    private readonly ItemsControl grilla;
    private readonly Action<IFilaCopiable> quitar;
    private readonly HashSet<IFilaCopiable> elegidas = [];
    private IFilaCopiable? ancla;
    private string campoActual = "Codigo";
    private bool apretado;
    private bool arrastrando;

    public SeleccionFilas(ItemsControl grilla, Action<IFilaCopiable> quitar)
    {
        (this.grilla, this.quitar) = (grilla, quitar);
        grilla.AddHandler(InputElement.PointerPressedEvent, AlApretar, RoutingStrategies.Tunnel);
        grilla.AddHandler(InputElement.PointerMovedEvent, AlMover, RoutingStrategies.Tunnel);
        grilla.AddHandler(InputElement.PointerReleasedEvent, (_, _) => apretado = arrastrando = false, RoutingStrategies.Tunnel, handledEventsToo: true);
        grilla.AddHandler(InputElement.KeyDownEvent, AlTeclear, RoutingStrategies.Tunnel);
        grilla.AddHandler(InputElement.ContextRequestedEvent, AlPedirMenu, RoutingStrategies.Tunnel);
    }

    /// <summary>Las líneas elegidas, en el orden de la grilla.</summary>
    public IReadOnlyList<IFilaCopiable> Elegidas => Filas.Where(elegidas.Contains).ToList();

    private IEnumerable<IFilaCopiable> Filas => grilla.Items.OfType<IFilaCopiable>();

    private void AlApretar(object? sender, PointerPressedEventArgs e)
    {
        apretado = arrastrando = false;
        if (e.Source is not Control origen || origen.FindAncestorOfType<Button>(includeSelf: true) is not null
            || origen.FindAncestorOfType<ComboBox>(includeSelf: true) is not null)
        {
            return;
        }

        if (FilaEn(e.GetPosition(grilla)) is not { Cargado: true } fila)
        {
            Elegir([]);
            return;
        }

        var boton = e.GetCurrentPoint(grilla).Properties;
        var celda = CeldasGrilla.De<IFilaCopiable>(origen)?.Celda;
        var campo = celda?.Tag as string ?? "Codigo";
        if (boton.IsRightButtonPressed)
        {
            e.Handled = true; // si no, el campo movería el cursor
            if (!elegidas.Contains(fila))
            {
                Elegir([fila]);
                Pasar(fila, campo);
            }

            return;
        }

        if (!boton.IsLeftButtonPressed)
        {
            return;
        }

        if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            e.Handled = true;
            var nuevas = elegidas.Count == 0 && Quieta() is { } actual ? [actual] : elegidas.ToHashSet();
            if (!nuevas.Remove(fila))
            {
                nuevas.Add(fila);
            }

            ancla = fila;
            Elegir(nuevas);
            Pasar(fila, campo);
            return;
        }

        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift) && (ancla ?? Quieta()) is { } desde)
        {
            e.Handled = true;
            ancla = desde;
            Elegir(Rango(desde, fila));
            Pasar(fila, campo);
            return;
        }

        (ancla, apretado) = (fila, true);
        if (campo == "Actualiza" || celda is { IsKeyboardFocusWithin: true })
        {
            Elegir([]); // ya estaba en ese campo: ahora se edita
            return;
        }

        e.Handled = true;
        e.Pointer.Capture(grilla);
        Elegir([fila]);
        Pasar(fila, campo);
    }

    private void AlMover(object? sender, PointerEventArgs e)
    {
        if (!apretado || ancla is null || !e.GetCurrentPoint(grilla).Properties.IsLeftButtonPressed)
        {
            return;
        }

        var hasta = FilaEn(e.GetPosition(grilla));
        if (!arrastrando && (hasta is null || hasta == ancla))
        {
            return;
        }

        e.Handled = true;
        if (!arrastrando)
        {
            arrastrando = true;
            Pasar(ancla, campoActual); // si se estaba editando, deja de marcar el texto
        }

        if (hasta is not null)
        {
            Elegir(Rango(ancla, hasta));
        }
    }

    private void AlTeclear(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.Apps)
        {
            return;
        }

        // Va antes que el campo: los de número cambian el valor con las flechas.
        if (e.Key is Key.Up or Key.Down && e.KeyModifiers == KeyModifiers.None && CeldasGrilla.De<IFilaCopiable>(e.Source) is var (celda, fila))
        {
            e.Handled = true;
            var filas = Filas.ToList();
            var indice = filas.IndexOf(fila) + (e.Key == Key.Up ? -1 : 1);
            Elegir([]);
            if (indice >= 0 && indice < filas.Count)
            {
                ancla = filas[indice];
                Pasar(filas[indice], filas[indice].Cargado ? (string)celda.Tag! : "Codigo");
            }

            return;
        }

        // Izquierda y derecha: el campo de al lado, si no hay texto por recorrer.
        if (e.KeyModifiers == KeyModifiers.None && CeldasGrilla.De<IFilaCopiable>(e.Source) is var (origen, renglon) && renglon.Cargado
            && Teclado.EnElBorde(origen, e.Key) is { } paso && !(Equals(origen.Tag, "Codigo") && Teclado.Editado(origen)))
        {
            e.Handled = true;
            var campos = CeldasGrilla.Campos(grilla, renglon);
            if (campos.ElementAtOrDefault(campos.IndexOf((string)origen.Tag!) + paso) is { } vecino)
            {
                Elegir([]);
                ancla = renglon;
                Pasar(renglon, vecino);
            }

            return;
        }

        if (e.Key == Key.Delete && e.KeyModifiers == KeyModifiers.None && ParaBorrar() is { Count: > 0 } borrar)
        {
            e.Handled = true;
            Quitar(borrar);
            return;
        }

        Elegir([]);
    }

    /// <summary>Escribiendo en un campo, Supr borra texto; con líneas elegidas o pasando con las flechas, borra las líneas.</summary>
    private IReadOnlyList<IFilaCopiable> ParaBorrar() =>
        Elegidas is { Count: > 1 } varias ? varias : Quieta() is { } una ? [una] : [];

    /// <summary>La línea en la que se está parado sin editarla.</summary>
    private IFilaCopiable? Quieta() =>
        TopLevel.GetTopLevel(grilla)?.FocusManager?.GetFocusedElement() is TextBox { DataContext: IFilaCopiable { Cargado: true } fila } texto
            && grilla.IsVisualAncestorOf(texto) && Teclado.SinEditar(texto) ? fila : null;

    private void Quitar(IReadOnlyList<IFilaCopiable> filas)
    {
        var lugar = Filas.ToList().IndexOf(filas[0]);
        Elegir([]);
        ancla = null;
        foreach (var fila in filas)
        {
            quitar(fila);
        }

        if (Filas.ElementAtOrDefault(lugar) is { Cargado: true } siguiente)
        {
            Pasar(siguiente, "Codigo");
        }
    }

    private void AlPedirMenu(object? sender, ContextRequestedEventArgs e)
    {
        var fila = e.TryGetPosition(grilla, out var punto) ? FilaEn(punto) : Quieta();
        if (fila is not { Cargado: true })
        {
            return; // en el renglón vacío queda el menú del campo, para pegar
        }

        e.Handled = true;
        if (!elegidas.Contains(fila))
        {
            Elegir([fila]);
        }

        var filas = Elegidas;
        var menu = new MenuFlyout();
        var eliminar = new MenuItem
        {
            Header = filas.Count == 1 ? "Eliminar línea completa (Supr)" : $"Eliminar {filas.Count} líneas completas (Supr)",
        };
        eliminar.Click += (_, _) => Quitar(filas);
        var copiar = new MenuItem { Header = "Copiar" };
        Agregar("Copiar código", CampoFila.Codigo);
        Agregar("Copiar descripción", CampoFila.Descripcion);
        if (filas.Any(f => f.Datos.Proveedor is not null))
        {
            Agregar("Copiar proveedor", CampoFila.Proveedor);
        }

        Agregar("Copiar cantidad", CampoFila.Cantidad);
        Agregar("Copiar precio", CampoFila.Precio);
        copiar.Items.Add(new Separator());
        Agregar("Copiar toda la línea", CampoFila.Todo);
        menu.Items.Add(eliminar);
        menu.Items.Add(copiar);

        // El menú se lleva el foco: al cerrarlo se vuelve a la línea.
        menu.Closed += (_, _) =>
        {
            if (Filas.Contains(fila))
            {
                Pasar(fila, campoActual);
            }
        };
        menu.ShowAt(grilla, showAtPointer: true);

        void Agregar(string texto, CampoFila campo)
        {
            var opcion = new MenuItem { Header = texto };
            opcion.Click += async (_, _) =>
            {
                if (TopLevel.GetTopLevel(grilla)?.Clipboard is { } portapapeles)
                {
                    await portapapeles.SetTextAsync(CopiaFilas.Texto(filas.Select(f => f.Datos), campo));
                }
            };
            copiar.Items.Add(opcion);
        }
    }

    private void Pasar(IFilaCopiable fila, string campo)
    {
        campoActual = campo;
        CeldasGrilla.Pasar(grilla, fila, campo);
    }

    private IEnumerable<IFilaCopiable> Rango(IFilaCopiable desde, IFilaCopiable hasta)
    {
        var filas = Filas.ToList();
        var (a, b) = (filas.IndexOf(desde), filas.IndexOf(hasta));
        return a < 0 || b < 0 ? [hasta] : filas.Skip(Math.Min(a, b)).Take(Math.Abs(a - b) + 1).Where(f => f.Cargado);
    }

    private void Elegir(IEnumerable<IFilaCopiable> filas)
    {
        var nuevas = filas.ToList();
        if (nuevas.Count == 0 && elegidas.Count == 0)
        {
            return;
        }

        elegidas.Clear();
        elegidas.UnionWith(nuevas);
        foreach (var fila in Filas)
        {
            grilla.ContainerFromItem(fila)?.GetVisualDescendants().OfType<Border>().FirstOrDefault(b => b.Classes.Contains("fila"))
                ?.Classes.Set("elegida", elegidas.Contains(fila));
        }
    }

    private IFilaCopiable? FilaEn(Point punto) => Filas.FirstOrDefault(f =>
        grilla.ContainerFromItem(f) is { } c && c.TranslatePoint(default, grilla) is { } arriba && punto.Y >= arriba.Y && punto.Y < arriba.Y + c.Bounds.Height);
}
