using Avalonia.Controls;
using Avalonia.Threading;
using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Client.Vistas;

public partial class VentanaPrincipal : Window
{
    public VentanaPrincipal()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is VentanaPrincipalViewModel vm)
            {
                // Al abrir Ctrl+2 el foco va directo a la clave: se escribe y Enter.
                vm.CambioModoAbierto += () => Dispatcher.UIThread.Post(() =>
                {
                    if (ClaveModo.IsVisible)
                    {
                        ClaveModo.Focus();
                    }
                    else
                    {
                        ComboModo.Focus();
                    }
                }, DispatcherPriority.Input);
            }
        };
    }
}
