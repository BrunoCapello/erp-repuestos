using Avalonia.Controls;
using ErpRepuestos.Client.Comportamientos;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Client.Vistas;

public partial class VistaComprobantes : UserControl
{
    public VistaComprobantes()
    {
        InitializeComponent();
        Exportar.Click += async (_, _) => await Exportador.GuardarAsync(this);
        Listado.AlEnter(Texto, async () =>
        {
            if (Vm is { } vm)
            {
                await vm.BuscarAsync();
                Lista.Focus();
            }
        });
        Listado.AlAbrir(Lista, async () =>
        {
            if (Vm is { Seleccionada: not null } vm)
            {
                await vm.AbrirAsync();
            }
        });
        Listado.AlEscape(this, () =>
        {
            if (Vm is not { Abierto: true } vm)
            {
                return false;
            }

            _ = vm.VolverAsync();
            return true;
        });
        AttachedToVisualTree += (_, _) => Teclado.Enfocar(Texto);
    }

    private ComprobantesViewModel? Vm => DataContext as ComprobantesViewModel;
}
