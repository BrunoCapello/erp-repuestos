using Avalonia.Controls;
using ErpRepuestos.Client.Servicios;

namespace ErpRepuestos.Client.Vistas;

public partial class VistaLibroIva : UserControl
{
    public VistaLibroIva()
    {
        InitializeComponent();
        Exportar.Click += async (_, _) => await Exportador.GuardarAsync(this);
    }
}
