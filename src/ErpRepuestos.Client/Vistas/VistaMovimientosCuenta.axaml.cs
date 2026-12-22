using Avalonia.Controls;
using ErpRepuestos.Client.Comportamientos;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Client.Vistas;

public partial class VistaMovimientosCuenta : UserControl
{
    public VistaMovimientosCuenta()
    {
        InitializeComponent();
        Exportar.Click += async (_, _) => await Exportador.GuardarAsync(this);
        AttachedToVisualTree += (_, _) =>
        {
            if (Vm is { Buscador.Elegida: null })
            {
                Buscador.EnfocarCodigo();
            }
        };
    }

    private MovimientosCuentaViewModel? Vm => DataContext as MovimientosCuentaViewModel;
}
