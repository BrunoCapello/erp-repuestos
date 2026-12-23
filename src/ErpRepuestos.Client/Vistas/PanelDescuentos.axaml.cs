using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using ErpRepuestos.Client.Comportamientos;
using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Client.Vistas;

public partial class PanelDescuentos : UserControl
{
    private DescuentosClienteViewModel? modelo;

    public PanelDescuentos()
    {
        InitializeComponent();
        AlEnter(Porcentaje, m =>
        {
            Agregar.Focus(); // que el número escrito llegue al modelo antes de agregar
            m.Agregar();
        });
        Lista.DoubleTapped += (_, _) =>
        {
            if (modelo?.ModificarCommand.CanExecute(null) == true)
            {
                modelo.Modificar();
            }
        };
        DataContextChanged += (_, _) =>
        {
            if (modelo is not null)
            {
                modelo.PorcentajePedido -= IrAlPorcentaje;
            }

            modelo = DataContext as DescuentosClienteViewModel;
            if (modelo is not null)
            {
                modelo.PorcentajePedido += IrAlPorcentaje;
            }
        };
    }

    private void IrAlPorcentaje() => Teclado.Enfocar(Porcentaje);

    private void AlEnter(Control control, Action<DescuentosClienteViewModel> hacer) =>
        control.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Enter && modelo is not null)
            {
                e.Handled = true;
                hacer(modelo);
            }
        }, RoutingStrategies.Tunnel);
}
