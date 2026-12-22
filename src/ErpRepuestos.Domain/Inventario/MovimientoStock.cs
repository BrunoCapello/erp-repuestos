namespace ErpRepuestos.Domain.Inventario;

/// <summary>
/// Un cambio de stock de un artículo en un depósito. Es el historial: no se modifica ni se borra;
/// si algo se cargó mal, se corrige con otro movimiento.
/// </summary>
public class MovimientoStock
{
    public long Id { get; set; }

    public Guid ArticuloId { get; set; }

    public Guid DepositoId { get; set; }

    /// <summary>Fecha del movimiento que eligió el usuario (por ejemplo, el día del inventario).</summary>
    public DateOnly Fecha { get; set; }

    /// <summary>Cuándo se registró en el sistema.</summary>
    public DateTimeOffset RegistradoEn { get; set; }

    public required string Usuario { get; set; }

    public TipoMovimientoStock Tipo { get; set; }

    public MotivoMovimientoStock Motivo { get; set; }

    /// <summary>Unidades que entran (positivo) o salen (negativo).</summary>
    public decimal Cantidad { get; set; }

    public decimal StockAnterior { get; set; }

    public decimal StockNuevo { get; set; }

    /// <summary>
    /// Costo unitario en pesos, sin IVA, al momento del movimiento (con la cotización vigente si el artículo está en dólares).
    /// Lo toma el sistema solo; sirve para valorizar las diferencias de inventario.
    /// </summary>
    public decimal CostoUnitario { get; set; }

    public string? Observaciones { get; set; }

    /// <summary>Comprobante de venta que generó el movimiento (factura, presupuesto o nota de crédito).</summary>
    public Guid? ComprobanteId { get; set; }

    /// <summary>Comprobante de compra que generó el movimiento.</summary>
    public Guid? CompraId { get; set; }
}

public enum TipoMovimientoStock
{
    /// <summary>Entran unidades.</summary>
    Ingreso = 1,

    /// <summary>Salen unidades.</summary>
    Egreso = 2,

    /// <summary>Se contó el artículo y el stock pasa a ser lo contado.</summary>
    Conteo = 3,
}

public enum MotivoMovimientoStock
{
    AjusteManual = 1,
    Inventario = 2,

    /// <summary>Stock inicial traído del sistema anterior al migrar.</summary>
    SaldoInicial = 3,

    /// <summary>Salida por una factura o un presupuesto.</summary>
    Venta = 4,

    /// <summary>Entrada por una nota de crédito (devolución del cliente).</summary>
    DevolucionVenta = 5,

    /// <summary>Entrada por una factura de proveedor.</summary>
    Compra = 6,

    /// <summary>Salida por una nota de crédito de proveedor (se le devuelve mercadería).</summary>
    DevolucionCompra = 7,

    /// <summary>Se anuló un comprobante de compra que había movido stock.</summary>
    AnulacionCompra = 8,
}
