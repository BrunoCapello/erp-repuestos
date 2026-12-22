using ErpRepuestos.Domain.Compras;

namespace ErpRepuestos.Domain.Articulos;

/// <summary>
/// Un proveedor que trae el artículo. Puede haber varios. Se carga a mano en la ficha o solo, al recibir una factura
/// de compra con ese artículo.
/// </summary>
public class ArticuloProveedor
{
    public const int LargoMaximoCodigo = 50;

    public Guid ArticuloId { get; set; }

    public Articulo? Articulo { get; set; }

    public Guid ProveedorId { get; set; }

    public Proveedor? Proveedor { get; set; }

    /// <summary>Con qué código identifica el proveedor a este artículo (el de su lista de precios).</summary>
    public string? CodigoArticulo { get; set; }

    /// <summary>A cuánto lo vende según su lista, sin IVA y antes de su bonificación. Vacío: no se sabe.</summary>
    public decimal? Precio { get; private set; }

    public Moneda MonedaPrecio { get; private set; } = Moneda.Pesos;

    /// <summary>Desde cuándo vale ese precio.</summary>
    public DateOnly? VigenciaPrecio { get; private set; }

    /// <summary>La vigencia cambia solo si el precio es otro: volver a guardar la ficha no lo hace parecer nuevo.</summary>
    public void PonerPrecio(decimal? precio, Moneda moneda, DateOnly? vigencia)
    {
        if (precio is null)
        {
            (Precio, MonedaPrecio, VigenciaPrecio) = (null, Moneda.Pesos, null);
        }
        else if (precio != Precio || moneda != MonedaPrecio)
        {
            (Precio, MonedaPrecio, VigenciaPrecio) = (precio, moneda, vigencia);
        }
    }

    /// <summary>Último ingreso según el sistema anterior. Si después se cargó una compra acá, manda la compra.</summary>
    public DateOnly? UltimoIngresoAnterior { get; set; }
}
