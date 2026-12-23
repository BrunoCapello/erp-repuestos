using Avalonia.Controls;
using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Client.Vistas;

public partial class VistaListasPrecios : UserControl
{
    public VistaListasPrecios() => InitializeComponent();

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        foreach (var columna in Grilla.Columns.Where(c => c.Tag is "Costo"))
        {
            columna.IsVisible = DataContext is ListasPreciosViewModel { VeCostos: true };
        }
    }
}
