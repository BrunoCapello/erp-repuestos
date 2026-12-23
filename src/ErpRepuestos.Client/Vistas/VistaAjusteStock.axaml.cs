using Avalonia.Controls;
using ErpRepuestos.Client.Comportamientos;
using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Client.Vistas;

public partial class VistaAjusteStock : UserControl
{
    private AjusteStockViewModel? vm;

    public VistaAjusteStock()
    {
        InitializeComponent();

        // Al abrir la pantalla, el cursor arranca en el artículo.
        AttachedToVisualTree += (_, _) => Buscador.Enfocar();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (vm is not null)
        {
            vm.FocoPedido -= Enfocar;
        }

        vm = DataContext as AjusteStockViewModel;
        if (vm is not null)
        {
            vm.FocoPedido += Enfocar;
        }
    }

    private void Enfocar(string campo) => Teclado.Enfocar(vm?.Solapa == AjusteStockViewModel.SolapaConteo ? CantidadContada : CantidadIngreso);
}
