using CommunityToolkit.Mvvm.ComponentModel;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Un proveedor del artículo, en la solapa Proveedores de la ficha.</summary>
public sealed partial class RenglonProveedor : ObservableObject
{
    public RenglonProveedor(IEnumerable<Opcion> opciones, string texto = "", string codigoArticulo = "", DateOnly? ultimoIngreso = null)
    {
        Proveedor.Cargar(opciones);
        Proveedor.Texto = texto;
        this.codigoArticulo = codigoArticulo;
        UltimoIngreso = ultimoIngreso;
    }

    /// <summary>Se elige igual que en el filtro: por código o por una parte de la razón social.</summary>
    public FiltroProveedor Proveedor { get; } = new();

    /// <summary>Cómo llama el proveedor a este artículo.</summary>
    [ObservableProperty]
    private string codigoArticulo;

    /// <summary>Sale de las compras: no se escribe.</summary>
    public DateOnly? UltimoIngreso { get; }

    public string TextoIngreso => UltimoIngreso?.ToString("dd/MM/yyyy") ?? "Sin compras";
}
