using Avalonia.Controls;
using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Client.Vistas;

public partial class VistaAjusteStock : UserControl
{
    public VistaAjusteStock()
    {
        InitializeComponent();

        // El desplegable de la descripción busca en la API mientras se escribe.
        Descripcion.AsyncPopulator = (texto, ct) =>
            DataContext is AjusteStockViewModel vm ? vm.BuscarPorDescripcionAsync(texto, ct) : Task.FromResult<IEnumerable<object>>([]);
    }
}
