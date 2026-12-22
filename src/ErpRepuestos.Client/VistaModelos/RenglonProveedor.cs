using CommunityToolkit.Mvvm.ComponentModel;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Un proveedor del artículo, en la solapa Proveedores de la ficha.</summary>
public sealed partial class RenglonProveedor : ObservableObject
{
    public RenglonProveedor(IEnumerable<Opcion> opciones, string texto = "", string codigoArticulo = "", DateOnly? ultimoIngreso = null,
        decimal? precio = null, string moneda = "Pesos", DateOnly? vigencia = null)
    {
        Proveedor.Cargar(opciones);
        Proveedor.Texto = texto;
        this.codigoArticulo = codigoArticulo;
        UltimoIngreso = ultimoIngreso;
        this.precio = precio;
        monedaPrecio = Monedas.First(m => m.Valor == moneda);
        Vigencia = vigencia;
    }

    /// <summary>Se elige igual que en el filtro: por código o por una parte de la razón social.</summary>
    public FiltroProveedor Proveedor { get; } = new();

    /// <summary>Cómo llama el proveedor a este artículo.</summary>
    [ObservableProperty]
    private string codigoArticulo;

    public static IReadOnlyList<OpcionTexto> Monedas => CompraViewModel.Monedas;

    /// <summary>A cuánto lo vende, sin IVA. Es el que propone la orden de compra.</summary>
    [ObservableProperty]
    private decimal? precio;

    [ObservableProperty]
    private OpcionTexto monedaPrecio;

    /// <summary>Desde cuándo vale el precio. Al cambiarlo y guardar, pasa a ser hoy.</summary>
    public DateOnly? Vigencia { get; }

    public string TextoVigencia => Vigencia?.ToString("dd/MM/yyyy") ?? "—";

    /// <summary>Sale de las compras: no se escribe.</summary>
    public DateOnly? UltimoIngreso { get; }

    public string TextoIngreso => UltimoIngreso?.ToString("dd/MM/yyyy") ?? "Sin compras";
}
