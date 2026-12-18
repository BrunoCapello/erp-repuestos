using Avalonia.Controls;

namespace ErpRepuestos.Client.Vistas;

public partial class VentanaLogin : Window
{
    public VentanaLogin()
    {
        InitializeComponent();
        Opened += (_, _) => CampoUsuario.Focus();
    }
}
