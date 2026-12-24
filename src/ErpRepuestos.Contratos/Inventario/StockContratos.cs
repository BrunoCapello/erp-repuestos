namespace ErpRepuestos.Contratos.Inventario;

public sealed record DepositoDto(Guid Id, string Nombre, string? Direccion);

/// <summary>Filtros de la consulta de stock. Vacío = sin filtrar por ese campo.</summary>
/// <param name="Deposito">Si viene, el stock es el de ese depósito; si no, la suma de todos.</param>
/// <param name="MenorACero">Junto con <paramref name="IgualACero"/> y <paramref name="MayorACero"/> eligen qué artículos se muestran según su stock. Si no se marca ninguno, se muestran todos.</param>
/// <param name="Fecha">El stock como quedó al final de ese día. Vacío: el de ahora.</param>
/// <param name="Costo">"Reposicion" (vacío) o "UltimaCompra": lo que se pagó en la última factura; si no tiene, el de reposición.</param>
/// <param name="Texto">Código propio, código de origen o palabras de la descripción.</param>
/// <param name="BajoMinimo">Solo los que tienen un mínimo cargado y están por debajo. No se combina con <paramref name="MenorACero"/>, <paramref name="IgualACero"/> ni <paramref name="MayorACero"/>.</param>
public sealed record FiltroStockDto(
    int? CodigoDesde = null,
    int? CodigoHasta = null,
    Guid? Marca = null,
    Guid? Familia = null,
    Guid? Rubro = null,
    Guid? Deposito = null,
    bool? MenorACero = null,
    bool? IgualACero = null,
    bool? MayorACero = null,
    DateOnly? Fecha = null,
    string? Costo = null,
    string? Texto = null,
    bool? BajoMinimo = null);

/// <summary>Una fila de la consulta. El costo está en pesos (los de dólares se pasan con la cotización vigente) y sin IVA.</summary>
/// <param name="CostoUnitario">Vacío, igual que lo valorizado, si quien consulta no puede ver los costos.</param>
/// <param name="EnTransito">Lo pedido en órdenes de compra que todavía no llegó.</param>
public sealed record StockArticuloDto(
    Guid ArticuloId,
    string Codigo,
    string Descripcion,
    string? Rubro,
    decimal Stock,
    decimal? CostoUnitario,
    decimal? Valorizado,
    decimal EnTransito = 0,
    string? CodigoProveedor = null,
    string? Proveedor = null,
    decimal Minimo = 0)
{
    /// <summary>Lo que falta para llegar al mínimo.</summary>
    public decimal Faltan => Math.Max(Minimo - Stock, 0);
}

/// <param name="Total">Suma de lo valorizado (stock por costo) de todas las filas.</param>
/// <param name="SinCosto">Cuántas filas tienen costo cero: su valorizado no suma.</param>
public sealed record ConsultaStockDto(
    IReadOnlyList<StockArticuloDto> Items,
    decimal? Total,
    int SinCosto,
    decimal? CotizacionDolar)
{
    public ConsultaStockDto SinCostos() => this with
    {
        Items = Items.Select(i => i with { CostoUnitario = null, Valorizado = null }).ToList(),
        Total = null,
        SinCosto = 0,
    };
}

public sealed record StockEnDepositoDto(Guid DepositoId, string Deposito, decimal Cantidad);

/// <summary>Stock de un artículo en cada depósito activo (los que nunca tuvieron movimientos figuran con cero).</summary>
public sealed record StockArticuloDetalleDto(
    Guid ArticuloId,
    string Codigo,
    string Descripcion,
    bool PermiteStockNegativo,
    IReadOnlyList<StockEnDepositoDto> Depositos,
    decimal Total);

/// <summary>Ajuste manual de stock.</summary>
/// <param name="Tipo">"Ingreso" (suma), "Egreso" (resta) o "Conteo" (el stock pasa a ser <paramref name="Cantidad"/>).</param>
/// <param name="Motivo">"AjusteManual" o "Inventario".</param>
/// <param name="Fecha">Día del ajuste. Vacío: hoy.</param>
public sealed record NuevoAjusteStockDto(
    Guid ArticuloId,
    Guid DepositoId,
    string Tipo,
    decimal Cantidad,
    string Motivo,
    string? Observaciones = null,
    DateOnly? Fecha = null);

public sealed record MovimientoStockDto(
    long Id,
    DateOnly Fecha,
    DateTimeOffset RegistradoEn,
    string Usuario,
    string Deposito,
    string Tipo,
    string Motivo,
    decimal Cantidad,
    decimal StockAnterior,
    decimal StockNuevo,
    string? Observaciones,
    decimal? CostoUnitario = null);
