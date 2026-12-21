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

        // El desplegable de la descripción busca en la API mientras se escribe.
        Descripcion.AsyncPopulator = (texto, ct) =>
            DataContext is AjusteStockViewModel actual ? actual.BuscarPorDescripcionAsync(texto, ct) : Task.FromResult<IEnumerable<object>>([]);

        // Al abrir la pantalla, el cursor arranca en el código.
        AttachedToVisualTree += (_, _) => Teclado.Enfocar(Codigo);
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

    private void Enfocar(string campo) => Teclado.Enfocar(campo switch
    {
        "Codigo" => Codigo,
        _ when vm?.Solapa == AjusteStockViewModel.SolapaConteo => CantidadContada,
        _ => CantidadIngreso,
    });
}
