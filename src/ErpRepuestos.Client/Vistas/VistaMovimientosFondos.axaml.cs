using Avalonia.Controls;
using ErpRepuestos.Client.Comportamientos;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Client.Vistas;

public partial class VistaMovimientosFondos : UserControl
{
    public VistaMovimientosFondos()
    {
        InitializeComponent();
        Exportar.Click += async (_, _) => await Exportador.GuardarAsync(this);
        Listado.AlEnter(Filtros, () => Vm?.BuscarAsync() ?? Task.CompletedTask);
        Listado.AlEscape(this, () =>
        {
            if (Vm is not { MostrarCarga: true } vm)
            {
                return false;
            }

            vm.Cancelar();
            return true;
        });
    }

    private MovimientosFondosViewModel? Vm => DataContext as MovimientosFondosViewModel;
}
