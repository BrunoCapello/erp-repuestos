using Avalonia.Controls;
using ErpRepuestos.Client.Comportamientos;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Client.Vistas;

public partial class VistaChequesPropios : UserControl
{
    public VistaChequesPropios()
    {
        InitializeComponent();
        Exportar.Click += async (_, _) => await Exportador.GuardarAsync(this);
        Listado.AlEnter(Filtros, () => Vm?.BuscarAsync() ?? Task.CompletedTask);
        Listado.AlEscape(this, () =>
        {
            if (Vm is not { Formulario: not null } vm)
            {
                return false;
            }

            vm.Cancelar();
            return true;
        });
        Listado.AlAbrir(Lista, () =>
        {
            Vm?.PedirDebito();
            return Task.CompletedTask;
        });
    }

    private ChequesPropiosViewModel? Vm => DataContext as ChequesPropiosViewModel;
}
