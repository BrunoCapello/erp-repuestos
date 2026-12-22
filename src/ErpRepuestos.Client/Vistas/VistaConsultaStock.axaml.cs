using Avalonia.Controls;
using ErpRepuestos.Client.Servicios;

namespace ErpRepuestos.Client.Vistas;

public partial class VistaConsultaStock : UserControl
{
    public VistaConsultaStock()
    {
        InitializeComponent();
        Exportar.Click += async (_, _) => await Exportador.GuardarAsync(this);
    }
}
