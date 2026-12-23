using Avalonia.Controls;
using ErpRepuestos.Client.Comportamientos;
using ErpRepuestos.Client.Servicios;

namespace ErpRepuestos.Client.Vistas;

public partial class VistaConsultaVentas : UserControl
{
    public VistaConsultaVentas()
    {
        InitializeComponent();
        Exportar.Click += async (_, _) => await Exportador.GuardarAsync(this);
        AttachedToVisualTree += (_, _) => Teclado.Enfocar(Cliente);
    }
}
