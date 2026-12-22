using Avalonia.Controls;
using ErpRepuestos.Client.Comportamientos;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Client.Vistas;

public partial class VistaPlanillaCobros : UserControl
{
    public VistaPlanillaCobros()
    {
        InitializeComponent();
        Exportar.Click += async (_, _) => await Exportador.GuardarAsync(this);
        foreach (var campo in new[] { Codigo, RazonSocial, Cuit, Numero })
        {
            Listado.AlEnter(campo, () => Vm?.BuscarAsync() ?? Task.CompletedTask);
        }

        Listado.AlAbrir(Lista, () => Vm?.AbrirAsync() ?? Task.CompletedTask);
        Listado.AlEscape(this, () =>
        {
            if (Vm is not { Abierto: true } vm)
            {
                return false;
            }

            _ = vm.VolverAsync();
            return true;
        });
        AttachedToVisualTree += (_, _) => Teclado.Enfocar(Codigo);
    }

    private PlanillaCobrosViewModel? Vm => DataContext as PlanillaCobrosViewModel;

    /// <summary>Cheques propios solo hay en los pagos; tarjetas, solo en las cobranzas.</summary>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (Vm is { } vm)
        {
            Lista.Columns.First(c => Equals(c.Header, "Ch. propio")).IsVisible = vm.Textos.DeProveedores;
            Lista.Columns.First(c => Equals(c.Header, "Tarjeta")).IsVisible = !vm.Textos.DeProveedores;
            Lista.Columns.First(c => Equals(c.Header, "Pond. días")).IsVisible = vm.Textos.DeProveedores;
        }
    }
}
