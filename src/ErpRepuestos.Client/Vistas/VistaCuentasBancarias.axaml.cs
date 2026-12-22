using Avalonia.Controls;
using ErpRepuestos.Client.Comportamientos;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Client.Vistas;

public partial class VistaCuentasBancarias : UserControl
{
    public VistaCuentasBancarias()
    {
        InitializeComponent();

    }

    private CuentasBancariasViewModel? Vm => DataContext as CuentasBancariasViewModel;
}
