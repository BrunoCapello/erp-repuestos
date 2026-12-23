using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using ErpRepuestos.Client.Comportamientos;
using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Client.Vistas;

public partial class VistaClientes : UserControl
{
    private ClientesViewModel? modelo;

    public VistaClientes()
    {
        InitializeComponent();

        // Doble clic o Enter en una fila abre la ficha.
        Listado.DoubleTapped += (_, _) => Abrir();
        Listado.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                Abrir();
                e.Handled = true;
            }
        };
        AttachedToVisualTree += (_, _) =>
        {
            if (modelo is { VentanaAbierta: false })
            {
                Teclado.Enfocar(Barra);
            }
        };
        DataContextChanged += (_, _) =>
        {
            if (modelo is not null)
            {
                modelo.PropertyChanged -= AlCambiar;
            }

            modelo = DataContext as ClientesViewModel;
            if (modelo is not null)
            {
                modelo.PropertyChanged += AlCambiar;
            }
        };
    }

    /// <summary>La ficha abre siempre en General con el foco en la razón social; al cerrarla se vuelve al listado.</summary>
    private void AlCambiar(object? origen, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ClientesViewModel.VentanaAbierta))
        {
            return;
        }

        if (modelo!.VentanaAbierta)
        {
            Solapas.SelectedIndex = 0;
            Teclado.Enfocar(CampoRazon);
        }
        else
        {
            CeldasGrilla.EnfocarLista(Listado);
        }
    }

    private void Abrir()
    {
        if (DataContext is ClientesViewModel vm)
        {
            _ = vm.AbrirAsync();
        }
    }
}
