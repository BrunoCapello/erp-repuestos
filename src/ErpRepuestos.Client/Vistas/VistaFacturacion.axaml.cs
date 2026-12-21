using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ErpRepuestos.Client.Comportamientos;
using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Client.Vistas;

/// <summary>
/// El teclado de la facturación, como en el sistema anterior. Los manejadores van después de que cada campo procesó
/// la tecla (así el número ya quedó tomado) y deciden a dónde sigue el foco.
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
        Enter(CodigoArticulo, async () => await Vm.BuscarArticuloPorCodigoAsync());
        Enter(DescripcionArticulo, async () => await Vm.BuscarArticuloPorDescripcionAsync());
        Enter(Seleccion, () => { Vm.ElegirArticulo(null); return Task.CompletedTask; });
        // En los números, como en todas las pantallas: el primer Enter selecciona lo escrito y el segundo confirma.
        Enter(Cantidad, () => { Teclado.Enfocar(Bonificacion); return Task.CompletedTask; }, dobleEnter: true);
        Enter(Bonificacion, () => { Vm.AgregarRenglon(); return Task.CompletedTask; }, dobleEnter: true);
        Enter(Precio, () => { Vm.AgregarRenglon(); return Task.CompletedTask; }, dobleEnter: true);
        Enter(Renglones, () => { Vm.EditarRenglon(null); return Task.CompletedTask; });
        Renglones.DoubleTapped += (_, _) => Vm.EditarRenglon(null);
        Seleccion.DoubleTapped += (_, _) => Vm.ElegirArticulo(null);
        Enter(ListaPendientes, () => { Vm.ElegirPendiente(null); return Task.CompletedTask; });
        ListaPendientes.DoubleTapped += (_, _) => Vm.ElegirPendiente(null);
        Coincidencias.DoubleTapped += async (_, _) => await Vm.ElegirClienteAsync(null);
        Renglones.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Delete)
            {
                Vm.QuitarRenglon(null);
                e.Handled = true;
            }
        }, RoutingStrategies.Bubble, handledEventsToo: true);

        // Cobro: Enter en un monto vacío carga lo que falta; con todo asignado, Enter cierra el comprobante.
        foreach (var monto in new[] { MontoEfectivo, MontoDolares, MontoTarjeta, MontoTransferencia, MontoCheque, MontoCuentaCorriente })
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
            if (e.Key != Key.Escape || vm is null)
            {
                return;
            }

            if (vm.MostrarCobro)
            {
                vm.CancelarCobro();
                e.Handled = true;
            }
            else if (vm.MostrarPendientes)
            {
                vm.MostrarPendientes = false;
                Teclado.Enfocar(CodigoArticulo);
                e.Handled = true;
            }
            else if (vm.MostrarSeleccion || vm.MostrarCoincidencias)
            {
                vm.CancelarSeleccion();
                e.Handled = true;
            }
        }, RoutingStrategies.Tunnel);

        AttachedToVisualTree += (_, _) => Teclado.Enfocar(vm?.Cliente is null ? CodigoCliente : CodigoArticulo);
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
        }
    }

    /// <summary>
    /// Enter en el control ejecuta la acción (después de que el control tomó lo escrito). Con <paramref name="dobleEnter"/>,
    /// si lo escrito no está todo seleccionado, el primer Enter solo lo selecciona.
    /// </summary>
    private void Enter(Control control, Func<Task> accion, bool dobleEnter = false) =>
        control.AddHandler(KeyDownEvent, async (_, e) =>
        {
            if (e.Key != Key.Enter || vm is null || e.KeyModifiers != KeyModifiers.None)
            {
                return;
            }

            e.Handled = true;
            if (dobleEnter && (e.Source as Control)?.FindAncestorOfType<TextBox>(includeSelf: true) is { } texto
                && !TodoSeleccionado(texto))
            {
                texto.SelectAll();
                return;
            }

            await accion();
        }, RoutingStrategies.Bubble, handledEventsToo: true);

    private static bool TodoSeleccionado(TextBox texto)
    {
        var largo = texto.Text?.Length ?? 0;
        return largo == 0 || (Math.Min(texto.SelectionStart, texto.SelectionEnd) == 0
            && Math.Max(texto.SelectionStart, texto.SelectionEnd) == largo);
    }

    private void Enfocar(string campo)
    {
        Control? destino = campo switch
        {
            "Cliente" => CodigoCliente,
            "RazonSocial" => RazonSocial,
            "Coincidencias" => Coincidencias,
            "Codigo" => CodigoArticulo,
            "Cantidad" => Cantidad,
            "Bonificacion" => Bonificacion,
            "Seleccion" => Seleccion,
            "Pendientes" => ListaPendientes,
            "Cobro" => MontoEfectivo,
            _ => null,
        };
        if (destino is ListBox lista)
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                lista.Focus();
                (lista.ContainerFromIndex(Math.Max(0, lista.SelectedIndex)) as Control)?.Focus();
            });
            return;
        }

        Teclado.Enfocar(destino);
    }
}
