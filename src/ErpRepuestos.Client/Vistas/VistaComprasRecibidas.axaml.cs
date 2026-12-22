using Avalonia.Controls;
using ErpRepuestos.Client.Comportamientos;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Client.Vistas;

public partial class VistaComprasRecibidas : UserControl
{
    public VistaComprasRecibidas()
    {
        InitializeComponent();
        Exportar.Click += async (_, _) => await Exportador.GuardarAsync(this);
        ExportarOrdenes.Click += async (_, _) => await Exportador.GuardarAsync(this);
        Listado.AlEnter(Texto, async () =>
        {
            await (Vm?.BuscarAsync() ?? Task.CompletedTask);
            Lista.Focus();
        });
        Listado.AlAbrir(Lista, () => Vm?.AbrirAsync() ?? Task.CompletedTask);
        Listado.AlAbrir(Ordenes, () => Vm?.AbrirAsync() ?? Task.CompletedTask);
        Listado.AlEscape(this, () =>
        {
            if (Vm is not { Abierto: true } vm)
            {
                return false;
            }

            _ = vm.VolverAsync();
            return true;
        });
        AttachedToVisualTree += (_, _) => Teclado.Enfocar(Vm is { EsOrdenes: true } ? Proveedor : Texto);
    }

    private ComprasRecibidasViewModel? Vm => DataContext as ComprasRecibidasViewModel;
}
