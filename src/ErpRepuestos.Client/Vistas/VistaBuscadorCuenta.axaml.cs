using Avalonia.Controls;
using Avalonia.Threading;
using ErpRepuestos.Client.Comportamientos;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Client.Vistas;

public partial class VistaBuscadorCuenta : UserControl
{
    public VistaBuscadorCuenta()
    {
        InitializeComponent();
        Listado.AlEnter(Codigo, () => Vm?.BuscarCodigoAsync() ?? Task.CompletedTask);
        Listado.AlEnter(RazonSocial, () => Vm?.BuscarTextoAsync() ?? Task.CompletedTask);
        Listado.AlAbrir(Coincidencias, () => Vm?.ElegirAsync() ?? Task.CompletedTask);
    }

    private BuscadorCuentaViewModel? Vm => DataContext as BuscadorCuentaViewModel;

    private BuscadorCuentaViewModel? anterior;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (anterior is not null)
        {
            anterior.FocoPedido -= Enfocar;
        }

        anterior = Vm;
        if (anterior is not null)
        {
            anterior.FocoPedido += Enfocar;
        }
    }

    /// <summary>Lleva el foco al código.</summary>
    public void EnfocarCodigo() => Teclado.Enfocar(Codigo);

    private void Enfocar(string campo)
    {
        if (campo == "RazonSocial")
        {
            Teclado.Enfocar(RazonSocial);
            return;
        }

        // La lista recién se arma cuando se despliega.
        Dispatcher.UIThread.Post(() => (Coincidencias.ContainerFromIndex(0) ?? Coincidencias).Focus(), DispatcherPriority.Background);
    }
}
