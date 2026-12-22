using System.ComponentModel;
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
        AlEnter(Codigo, m => _ = m.BuscarCodigoAsync());
        AlEnter(Descripcion, m => _ = m.BuscarDescripcionAsync());
        AlEnter(Coincidencias, m => m.ElegirCoincidencia());
        AlEnter(Porcentaje, m =>
        {
            Agregar.Focus(); // que el número escrito llegue al modelo antes de agregar
            m.Agregar();
        });
        Coincidencias.DoubleTapped += (_, _) => modelo?.ElegirCoincidencia();
        Coincidencias.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && modelo is not null)
            {
                modelo.MostrarCoincidencias = false;
                e.Handled = true; // Esc cierra la lista, no la ficha
                Teclado.Enfocar(Descripcion);
            }
        };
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
                modelo.PropertyChanged -= AlCambiar;
            }

            modelo = DataContext as DescuentosClienteViewModel;
            if (modelo is not null)
            {
                modelo.PorcentajePedido += IrAlPorcentaje;
                modelo.PropertyChanged += AlCambiar;
            }
        };
    }

    private void IrAlPorcentaje() => Teclado.Enfocar(Porcentaje);

    private void AlCambiar(object? origen, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DescuentosClienteViewModel.MostrarCoincidencias) && modelo!.MostrarCoincidencias)
        {
            CeldasGrilla.EnfocarLista(Coincidencias);
        }
    }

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
