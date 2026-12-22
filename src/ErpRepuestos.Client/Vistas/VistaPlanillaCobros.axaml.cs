using Avalonia.Controls;
using ErpRepuestos.Client.Comportamientos;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Client.Vistas;

public partial class VistaPlanillaCobros : UserControl
{
    public VistaPlanillaCobros()
    {
        InitializeComponent();
        Exportar.Click += async (_, _) => await Exportador.GuardarAsync(this);
        Listado.AlEnter(Texto, () => Vm?.BuscarAsync() ?? Task.CompletedTask);
        Listado.AlAbrir(Lista, () => Vm?.AbrirAsync() ?? Task.CompletedTask);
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

    private PlanillaCobrosViewModel? Vm => DataContext as PlanillaCobrosViewModel;
}
