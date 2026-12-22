using System.ComponentModel;
using Avalonia.Controls;
using ErpRepuestos.Client.Comportamientos;
using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Client.Vistas;

public partial class VistaArticulos : UserControl
{
    private ArticulosViewModel? vm;

    public VistaArticulos()
    {
        InitializeComponent();

        // Doble clic o Enter en una fila abre la ficha para editar, como en el sistema anterior.
        Listado.AlAbrir(Grilla, () =>
        {
            if (vm?.EditarCommand.CanExecute(null) == true)
            {
                vm.EditarCommand.Execute(null);
            }

            return Task.CompletedTask;
        });
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (vm is not null)
        {
            vm.PropertyChanged -= AlCambiar;
        }

        vm = DataContext as ArticulosViewModel;
        if (vm is not null)
        {
            vm.PropertyChanged += AlCambiar;
            MostrarPrecios();
        }
    }

    private void AlCambiar(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ArticulosViewModel.Lista))
        {
            MostrarPrecios();
        }
    }

    /// <summary>De las columnas de precios quedan a la vista las de la lista elegida.</summary>
    private void MostrarPrecios()
    {
        foreach (var columna in Grilla.Columns.Where(c => c.Tag is string))
        {
            columna.IsVisible = Equals(columna.Tag, vm?.Lista.Valor);
        }
    }
}
