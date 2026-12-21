using Avalonia.Controls;
using Avalonia.Input;
using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Client.Vistas;

public partial class VistaArticulos : UserControl
{
    public VistaArticulos()
    {
        InitializeComponent();

        // Doble clic en una fila abre la ficha para editar, como en el sistema anterior.
        Listado.DoubleTapped += (_, _) => Editar();
        Listado.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                Editar();
                e.Handled = true;
            }
        };
    }

    private void Editar()
    {
        if (DataContext is ArticulosViewModel vm && vm.EditarCommand.CanExecute(null))
        {
            vm.EditarCommand.Execute(null);
        }
    }
}
