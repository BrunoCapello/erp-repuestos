using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ErpRepuestos.Client.Comportamientos;
using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Client.Vistas;

/// <summary>El mismo teclado que la facturación: Enter en cada celda decide a dónde sigue el foco.</summary>
public partial class VistaCompra : UserControl
{
    private CompraViewModel? vm;

    public VistaCompra()
    {
        InitializeComponent();
        Listado.AlAbrir(Seleccion, () =>
        {
            vm?.ElegirArticulo();
            return Task.CompletedTask;
        });
        Listado.AlAbrir(Lista, () => vm?.TraerElegidaAsync() ?? Task.CompletedTask);
        Listado.AlEscape(this, () =>
        {
            if (vm is not { HayVentanita: true })
            {
                return false;
            }

            vm.CerrarVentanita();
            return true;
        });
        Grilla.AddHandler(KeyDownEvent, AlPresionarEnGrilla, RoutingStrategies.Bubble, handledEventsToo: true);
        Grilla.AddHandler(GotFocusEvent, (_, e) =>
        {
            if (vm is not null && (e.Source as Control)?.DataContext is FilaCompra fila)
            {
                vm.FilaActual = fila;
            }
        }, RoutingStrategies.Bubble);

        // "Act.": se escribe S o N. También cambia con la barra espaciadora o con doble clic.
        Grilla.AddHandler(TextInputEvent, (_, e) => e.Handled |= CambiarActualiza(e.Source, e.Text), RoutingStrategies.Tunnel);
        Grilla.AddHandler(DoubleTappedEvent, (_, e) => CambiarActualiza(e.Source, " "), RoutingStrategies.Bubble, handledEventsToo: true);

        // La cabecera se carga a mano del papel: punto de venta, número, fecha, vencimiento y recién ahí los artículos.
        NumeroPapel.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e is { Key: Key.Enter, KeyModifiers: KeyModifiers.None, Handled: false })
            {
                e.Handled = true;
                if (Teclado.TodoSeleccionado(NumeroPapel))
                {
                    Enfocar("Fecha", null);
                }
            }
        }, RoutingStrategies.Bubble);
        Teclado.AlEnterEnFecha(FechaPapel, () =>
        {
            if (vm is { LlevaNumero: true })
            {
                Enfocar("Vence", null);
            }
            else
            {
                Enfocar("Codigo", vm?.Filas.LastOrDefault());
            }
        });
        Teclado.AlEnterEnFecha(Vence, () => Enfocar("Codigo", vm?.Filas.LastOrDefault()));
        AttachedToVisualTree += (_, _) => EnfocarInicio();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (vm is not null)
        {
            vm.FocoPedido -= Enfocar;
        }

        vm = DataContext as CompraViewModel;
        if (vm is not null)
        {
            vm.FocoPedido += Enfocar;

            // Entre dos compras abiertas la vista es la misma: solo cambian los datos.
            if (this.IsAttachedToVisualTree())
            {
                EnfocarInicio();
            }
        }
    }

    private static bool CambiarActualiza(object? origen, string? tecla)
    {
        if (CeldasGrilla.De<FilaCompra>(origen) is not ({ Tag: "Actualiza" } celda, var fila))
        {
            return false;
        }

        fila.ActualizaCosto = tecla?.ToUpperInvariant() switch
        {
            "S" => true,
            "N" => false,
            " " => !fila.ActualizaCosto,
            _ => fila.ActualizaCosto,
        };
        (celda as TextBox)?.SelectAll();
        return true;
    }

    private void EnfocarInicio() => Enfocar(vm is { HayProveedor: true } ? "Codigo" : "Proveedor", vm?.Filas.LastOrDefault());

    private void Enfocar(string campo, FilaCompra? fila)
    {
        switch (campo)
        {
            case "Proveedor":
                Buscador.EnfocarCodigo();
                break;
            case "Numero":
                Teclado.Enfocar(PuntoVenta);
                break;
            case "Fecha":
                Teclado.Enfocar(FechaPapel);
                break;
            case "Vence":
                Teclado.Enfocar(Vence);
                break;
            case "Confirmar":
                Teclado.Enfocar(Confirmar);
                break;
            case "Seleccion":
                CeldasGrilla.EnfocarLista(Seleccion);
                break;
            case "Lista":
                CeldasGrilla.EnfocarLista(Lista);
                break;
            default:
                if (fila is not null)
                {
                    CeldasGrilla.Enfocar(Grilla, fila, campo);
                }

                break;
        }
    }

    private async void AlPresionarEnGrilla(object? sender, KeyEventArgs e)
    {
        if (vm is null || CeldasGrilla.De<FilaCompra>(e.Source) is not var (celda, fila))
        {
            return;
        }

        var campo = (string)celda.Tag!;
        switch (e.Key, e.KeyModifiers)
        {
            case (Key.Delete, KeyModifiers.Control):
                e.Handled = true;
                vm.QuitarFila(fila);
                break;
            case (Key.Up or Key.Down, KeyModifiers.None):
                e.Handled = true;
                var indice = vm.Filas.IndexOf(fila) + (e.Key == Key.Up ? -1 : 1);
                if (indice >= 0 && indice < vm.Filas.Count)
                {
                    var destino = vm.Filas[indice];
                    Enfocar(destino.Cargado || campo is "Descripcion" or "CodigoOrigen" ? campo : "Codigo", destino);
                }

                break;
            case (Key.Enter, KeyModifiers.Control) when campo == "Descripcion":
                e.Handled = true;
                vm.UsarConcepto(fila);
                break;
            case (Key.Enter, KeyModifiers.None):
                e.Handled = true;
                await AvanzarAsync(vm, fila, campo, celda);
                break;
        }
    }

    /// <summary>Cantidad, precio y bonificación: el primer Enter selecciona lo escrito y el segundo sigue.</summary>
    private async Task AvanzarAsync(CompraViewModel compra, FilaCompra fila, string campo, Control celda)
    {
        switch (campo)
        {
            case "Codigo":
                await compra.BuscarCodigoAsync(fila);
                break;
            case "CodigoOrigen":
                await compra.BuscarCodigoOrigenAsync(fila);
                break;
            case "Descripcion":
                await compra.BuscarDescripcionAsync(fila);
                break;
            default:
                if (!Teclado.TodoSeleccionado(celda))
                {
                    break;
                }

                if (campo == "Bonificacion")
                {
                    compra.ConfirmarFila(fila);
                }
                else
                {
                    Enfocar(campo == "Cantidad" ? "Precio" : campo == "Precio" && compra.EsFactura && fila.EsArticulo ? "Actualiza" : "Bonificacion", fila);
                }

                break;
        }
    }
}
