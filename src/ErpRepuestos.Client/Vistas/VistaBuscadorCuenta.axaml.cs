using Avalonia.Controls;
using ErpRepuestos.Client.Comportamientos;
using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Client.Vistas;

public partial class VistaBuscadorCuenta : UserControl
{
    private BuscadorCuentaViewModel? vm;

    public VistaBuscadorCuenta()
    {
        InitializeComponent();
        Listado.AlEnter(Texto, () => vm?.BuscarAsync() ?? Task.CompletedTask);
        Listado.AlAbrir(Coincidencias, () => vm?.ElegirAsync() ?? Task.CompletedTask);
        Listado.AlEscape(Coincidencias, () =>
        {
            vm?.Cerrar();
            return true; // cierra la lista, no la ventana donde está
        });
        Texto.LostFocus += (_, _) => vm?.AlSalir();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (vm is not null)
        {
            vm.FocoPedido -= Enfocar;
        }

        vm = DataContext as BuscadorCuentaViewModel;
        if (vm is not null)
        {
            vm.FocoPedido += Enfocar;
        }
    }

    public void Enfocar() => Teclado.Enfocar(Texto);

    private void Enfocar(string campo)
    {
        if (campo == "Coincidencias")
        {
            CeldasGrilla.EnfocarLista(Coincidencias);
        }
        else
        {
            Enfocar();
        }
    }
}
