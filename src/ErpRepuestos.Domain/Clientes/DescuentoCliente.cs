namespace ErpRepuestos.Domain.Clientes;

/// <summary>
/// Descuento de un cliente en un rubro, una marca o un artículo. La venta lo propone como % de bonificación del
/// renglón. No se acumulan: vale el más específico (artículo, después marca, después rubro).
/// </summary>
public class DescuentoCliente
{
    public Guid ClienteId { get; set; }

    public TipoDescuentoCliente Tipo { get; set; }

    /// <summary>El rubro, la marca o el artículo, según <see cref="Tipo"/>.</summary>
    public Guid ReferenciaId { get; set; }

    public decimal Porcentaje { get; set; }

    /// <summary>El que le corresponde a un artículo, o 0 si ninguno lo alcanza.</summary>
    public static decimal Para(IReadOnlyCollection<DescuentoCliente> descuentos, Guid articuloId, Guid? marcaId, Guid? rubroId)
    {
        return (Buscar(TipoDescuentoCliente.Articulo, articuloId) ?? Buscar(TipoDescuentoCliente.Marca, marcaId)
            ?? Buscar(TipoDescuentoCliente.Rubro, rubroId))?.Porcentaje ?? 0;

        DescuentoCliente? Buscar(TipoDescuentoCliente tipo, Guid? id) => descuentos.FirstOrDefault(d => d.Tipo == tipo && d.ReferenciaId == id);
    }
}

public enum TipoDescuentoCliente
{
    Rubro = 1,
    Marca = 2,
    Articulo = 3,
}
