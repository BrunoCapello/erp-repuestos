using Avalonia.Controls;
using ErpRepuestos.Client.Comportamientos;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Client.Vistas;

public partial class VistaDeudas : UserControl
{
    public VistaDeudas()
    {
        InitializeComponent();
        Exportar.Click += async (_, _) => await Exportador.GuardarAsync(this);
        Listado.AlEnter(Texto, () => Vm?.BuscarAsync() ?? Task.CompletedTask);
        Listado.AlAbrir(Lista, () =>
        {
            Vm?.AbrirCuenta();
            return Task.CompletedTask;
        });
        AttachedToVisualTree += (_, _) => Teclado.Enfocar(Texto);
    }

    private DeudasViewModel? Vm => DataContext as DeudasViewModel;
}
