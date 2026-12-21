namespace ErpRepuestos.Domain.Inventario;

/// <summary>
/// Cuántas unidades de un artículo hay en un depósito. Hay una fila por artículo y depósito, y solo existe
/// desde el primer movimiento (si no está, el stock es cero). Cada cambio deja un <see cref="MovimientoStock"/>.
/// </summary>
public class StockDeposito
{
    public Guid ArticuloId { get; set; }

    public Guid DepositoId { get; set; }

    public decimal Cantidad { get; set; }

    /// <summary>Lo maneja la base (xmin de PostgreSQL). Los ajustes además bloquean la fila mientras calculan.</summary>
    public uint Version { get; set; }
}
