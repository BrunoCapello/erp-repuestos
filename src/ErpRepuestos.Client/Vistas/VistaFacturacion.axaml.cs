using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ErpRepuestos.Client.Comportamientos;
using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Client.Vistas;

/// <summary>
/// El teclado de la facturación, como en el sistema anterior. Se carga directo en la grilla: cada celda tiene su Tag
/// (Codigo, Descripcion, Cantidad, Bonificacion, Precio) y los manejadores van después de que la celda procesó la
/// tecla (así el número ya quedó tomado) y deciden a dónde sigue el foco.
/// </summary>
public partial class VistaFacturacion : UserControl
{
    private FacturacionViewModel? vm;

    public VistaFacturacion()
    {
        InitializeComponent();

        Enter(CodigoCliente, async () => await Vm.BuscarClientePorCodigoAsync());
        Enter(RazonSocial, async () => await Vm.BuscarClientePorRazonSocialAsync());
        Enter(Coincidencias, async () => await Vm.ElegirClienteAsync(null));
        Enter(CodigoVendedor, () => { Vm.BuscarVendedor();
            if (Vm.Cliente is not null && Vm.Error is null)
            {
                Enfocar("Codigo", Vm.Renglones.Last());
            }

            return Task.CompletedTask; });
        Enter(Seleccion, () => { Vm.ElegirArticulo(null); return Task.CompletedTask; });
        Seleccion.DoubleTapped += (_, _) => Vm.ElegirArticulo(null);
        Enter(ListaPendientes, () => { Vm.ElegirPendiente(null); return Task.CompletedTask; });
        Enter(ListaFacturas, async () => await Vm.ElegirFacturaAsync());
        ListaFacturas.DoubleTapped += async (_, _) => await Vm.ElegirFacturaAsync();
        ListaPendientes.DoubleTapped += (_, _) => Vm.ElegirPendiente(null);
        Coincidencias.DoubleTapped += async (_, _) => await Vm.ElegirClienteAsync(null);

        // Grilla: Enter en cada celda. En los números, el primer Enter selecciona lo escrito y el segundo confirma.
        Grilla.AddHandler(KeyDownEvent, AlPresionarEnGrilla, RoutingStrategies.Bubble, handledEventsToo: true);
        Grilla.AddHandler(GotFocusEvent, (_, e) =>
        {
            if (vm is not null && FilaDe(e.Source) is { } fila)
            {
                vm.RenglonActual = fila;
            }
        }, RoutingStrategies.Bubble);

        // Cobro: Enter en un monto vacío carga lo que falta; con todo asignado, Enter cierra el comprobante.
        foreach (var monto in new[] { MontoEfectivo, MontoDolares, MontoTarjeta, MontoTransferencia, MontoCheque })
        {
            monto.AddHandler(KeyDownEvent, async (_, e) =>
            {
                if (e.Key != Key.Enter || vm is null)
                {
                    return;
                }

                if (monto.Value is null or 0)
                {
                    vm.Completar((string)monto.Tag!);
                    e.Handled = true;
                }
                else if (vm.Diferencia == 0)
                {
                    e.Handled = true;
                    await vm.CerrarComprobanteCommand.ExecuteAsync(null);
                }
            }, RoutingStrategies.Tunnel);
        }

        // Esc cierra la ventanita que esté abierta.
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.F7 && vm is not null)
            {
                e.Handled = true;
                _ = vm.LlevaOriginal ? vm.BuscarFacturasAsync() : vm.TraerPendientesAsync(null);
                return;
            }

            if (e.Key != Key.Escape || vm is null)
            {
                return;
            }

            if (vm.MostrarCobro)
            {
                vm.CancelarCobro();
                e.Handled = true;
            }
            else if (vm.MostrarPendientes || vm.MostrarFacturas)
            {
                vm.MostrarPendientes = vm.MostrarFacturas = false;
                Enfocar("Codigo", vm.Renglones.LastOrDefault());
                e.Handled = true;
            }
            else if (vm.MostrarSeleccion || vm.MostrarCoincidencias)
            {
                vm.CancelarSeleccion();
                e.Handled = true;
            }
        }, RoutingStrategies.Tunnel);

        AttachedToVisualTree += (_, _) => EnfocarInicio();
    }

    /// <summary>Al entrar: el cliente, o la grilla si ya está elegido.</summary>
    private void EnfocarInicio()
    {
        if (vm?.Cliente is null)
        {
            Teclado.Enfocar(CodigoCliente);
        }
        else
        {
            Enfocar("Codigo", vm.Renglones.LastOrDefault());
        }
    }

    private FacturacionViewModel Vm => vm!;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (vm is not null)
        {
            vm.FocoPedido -= Enfocar;
        }

        vm = DataContext as FacturacionViewModel;
        if (vm is not null)
        {
            vm.FocoPedido += Enfocar;

            // Entre dos comprobantes abiertos la vista es la misma: solo cambian los datos.
            if (this.IsAttachedToVisualTree())
            {
                EnfocarInicio();
            }
        }
    }

    private async void AlPresionarEnGrilla(object? sender, KeyEventArgs e)
    {
        if (vm is null || e.Source is not Control origen || CeldaDe(origen) is not { } celda || FilaDe(celda) is not { } fila)
        {
            return;
        }

        if (e.Key == Key.Delete && e.KeyModifiers == KeyModifiers.Control)
        {
            e.Handled = true;
            vm.QuitarFila(fila);
            return;
        }

        if (e.Key == Key.Up && e.KeyModifiers == KeyModifiers.None && celda is TextBox or NumericUpDown)
        {
            e.Handled = true;
            Mover(fila, (string)celda.Tag!, -1);
            return;
        }

        if (e.Key == Key.Down && e.KeyModifiers == KeyModifiers.None && celda is TextBox or NumericUpDown)
        {
            e.Handled = true;
            Mover(fila, (string)celda.Tag!, +1);
            return;
        }

        if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }

        e.Handled = true;
        switch (celda.Tag)
        {
            case "Codigo":
                await vm.BuscarCodigoAsync(fila);
                break;
            case "Descripcion":
                await vm.BuscarDescripcionAsync(fila);
                break;
            case "Cantidad" when SoloSelecciona(origen):
                break;
            case "Cantidad":
                Enfocar("Bonificacion", fila);
                break;
            case "Bonificacion" or "Precio" when SoloSelecciona(origen):
                break;
            case "Bonificacion" or "Precio":
                vm.ConfirmarFila(fila);
                break;
        }
    }

    /// <summary>Flechas arriba y abajo: la misma celda en el renglón de al lado.</summary>
    private void Mover(RenglonVenta fila, string campo, int paso)
    {
        var indice = Vm.Renglones.IndexOf(fila) + paso;
        if (indice >= 0 && indice < Vm.Renglones.Count)
        {
            var destino = Vm.Renglones[indice];
            Enfocar(destino.Cargado || campo is "Codigo" or "Descripcion" ? campo : "Codigo", destino);
        }
    }

    /// <summary>Doble Enter: si lo escrito no está todo seleccionado, el primer Enter solo lo selecciona.</summary>
    private static bool SoloSelecciona(Control origen)
    {
        if (origen.FindAncestorOfType<TextBox>(includeSelf: true) is { } texto && !TodoSeleccionado(texto))
        {
            texto.SelectAll();
            return true;
        }

        return false;
    }

    private static Control? CeldaDe(object? origen) =>
        (origen as Control)?.GetSelfAndVisualAncestors().OfType<Control>()
            .FirstOrDefault(c => c is TextBox or NumericUpDown && c.Tag is string && c.DataContext is RenglonVenta
                && c.FindAncestorOfType<NumericUpDown>() is null);

    private static RenglonVenta? FilaDe(object? origen) => (origen as Control)?.DataContext as RenglonVenta;

    /// <summary>Enter en el control ejecuta la acción (después de que el control tomó lo escrito).</summary>
    private void Enter(Control control, Func<Task> accion) =>
        control.AddHandler(KeyDownEvent, async (_, e) =>
        {
            if (e.Key != Key.Enter || vm is null || e.KeyModifiers != KeyModifiers.None)
            {
                return;
            }

            e.Handled = true;
            await accion();
        }, RoutingStrategies.Bubble, handledEventsToo: true);

    private static bool TodoSeleccionado(TextBox texto)
    {
        var largo = texto.Text?.Length ?? 0;
        return largo == 0 || (Math.Min(texto.SelectionStart, texto.SelectionEnd) == 0
            && Math.Max(texto.SelectionStart, texto.SelectionEnd) == largo);
    }

    private void Enfocar(string campo, RenglonVenta? fila)
    {
        if (fila is not null)
        {
            // El renglón nuevo todavía no tiene su contenedor: se espera a que la grilla lo arme.
            Dispatcher.UIThread.Post(() =>
            {
                var contenedor = Grilla.ContainerFromItem(fila);
                contenedor?.BringIntoView();
                var celda = contenedor?.GetVisualDescendants().OfType<Control>()
                    .FirstOrDefault(c => c is TextBox or NumericUpDown && Equals(c.Tag, campo == "Precio" ? "Precio" : campo));
                Teclado.Enfocar(celda);
            }, DispatcherPriority.Background);
            return;
        }

        Control? destino = campo switch
        {
            "Cliente" => CodigoCliente,
            "RazonSocial" => RazonSocial,
            "Coincidencias" => Coincidencias,
            "Vendedor" => CodigoVendedor,
            "Seleccion" => Seleccion,
            "Pendientes" => ListaPendientes,
            "Facturas" => ListaFacturas,
            "Cobro" => MontoEfectivo,
            _ => null,
        };
        if (destino is ListBox lista)
        {
            Dispatcher.UIThread.Post(() =>
            {
                lista.Focus();
                (lista.ContainerFromIndex(Math.Max(0, lista.SelectedIndex)) as Control)?.Focus();
            });
            return;
        }

        Teclado.Enfocar(destino);
    }
}
