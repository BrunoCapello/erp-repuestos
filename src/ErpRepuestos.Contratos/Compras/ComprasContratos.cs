namespace ErpRepuestos.Contratos.Compras;

/// <summary>Un artículo para elegir en una compra.</summary>
/// <param name="Costo">El que tiene hoy, sin IVA, en su moneda.</param>
/// <param name="MonedaCosto">"Pesos" o "Dolares".</param>
/// <param name="Comprometido">Pedido por clientes y sin facturar.</param>
/// <param name="PorRecibir">Pedido en órdenes de compra y sin llegar.</param>
/// <param name="UltimoPrecio">Lo que se le pagó a este proveedor la última vez, sin la bonificación, en la moneda de ese comprobante.</param>
/// <param name="Sugerido">Cuánto pedir para cubrir los pedidos y el stock mínimo.</param>
public sealed record ArticuloCompraDto(
    Guid Id,
    string Codigo,
    string Descripcion,
    string? Marca,
    decimal Costo,
    string MonedaCosto,
    decimal PorcentajeIva,
    decimal Stock,
    decimal StockMinimo,
    decimal Comprometido,
    decimal PorRecibir,
    decimal? UltimoPrecio = null,
    string? MonedaUltimoPrecio = null,
    DateOnly? UltimaCompra = null,
    decimal Sugerido = 0);

/// <param name="ArticuloId">Vacío: un gasto o servicio escrito a mano.</param>
/// <param name="Cantidad">En una nota de crédito, en negativo.</param>
/// <param name="ActualizaCosto">Este precio pasa a ser el costo del artículo.</param>
/// <param name="ItemOrdenId">El renglón de la orden de compra que llega.</param>
public sealed record NuevoItemCompraDto(
    Guid? ArticuloId,
    string? Descripcion,
    decimal Cantidad,
    decimal PrecioUnitario,
    decimal Bonificacion = 0,
    decimal? PorcentajeIva = null,
    bool ActualizaCosto = false,
    long? ItemOrdenId = null);

/// <param name="Tipo">"OrdenCompra", "Factura", "NotaCredito" o "NotaDebito".</param>
/// <param name="Letra">A, B, C o M. La orden de compra no lleva.</param>
/// <param name="PuntoVenta">El del papel. La orden de compra se numera sola.</param>
/// <param name="MueveStock">false: solo importes (una diferencia de precio, por ejemplo).</param>
/// <param name="Cotizacion">Obligatoria si es en dólares.</param>
public sealed record NuevaCompraDto(
    string Tipo,
    Guid ProveedorId,
    IReadOnlyList<NuevoItemCompraDto> Items,
    string? Letra = null,
    int? PuntoVenta = null,
    long? Numero = null,
    DateOnly? Fecha = null,
    DateOnly? FechaRecepcion = null,
    DateOnly? FechaVencimiento = null,
    DateOnly? FechaEntrega = null,
    DateOnly? FechaImputable = null,
    Guid? DepositoId = null,
    string? Atencion = null,
    bool CuentaCorriente = true,
    string? ClaseComprobante = null,
    string? CuentaContable = null,
    string? Transporte = null,
    string Moneda = "Pesos",
    decimal? Cotizacion = null,
    bool MueveStock = true,
    decimal DescuentoPorcentaje = 0,
    decimal ImpuestosInternos = 0,
    decimal PercepcionIva = 0,
    decimal PercepcionIibb = 0,
    decimal Otros = 0,
    Guid? ComprobanteAsociadoId = null,
    string? Observaciones = null);

public sealed record ItemCompraDto(
    long Id,
    Guid? ArticuloId,
    string? Codigo,
    string Descripcion,
    decimal Cantidad,
    decimal PrecioUnitario,
    decimal? PrecioAnterior,
    decimal Bonificacion,
    decimal PorcentajeIva,
    decimal Total,
    bool ActualizaCosto,
    decimal CantidadRecibida,
    decimal Pendiente);

/// <param name="Estado">Orden de compra: "Pendiente", "Parcial", "Recibida" o "Anulada". El resto: "Vigente" o "Anulado".</param>
/// <param name="DiscriminaIva">Los precios van sin IVA.</param>
/// <param name="TotalPesos">El total en pesos, con la cotización del comprobante.</param>
public sealed record CompraDto(
    Guid Id,
    string Tipo,
    string Nombre,
    string Letra,
    string NumeroCompleto,
    string Estado,
    DateOnly Fecha,
    DateOnly? FechaRecepcion,
    DateOnly? FechaVencimiento,
    DateOnly? FechaEntrega,
    DateOnly? FechaImputable,
    DateTimeOffset RegistradoEn,
    string Usuario,
    Guid ProveedorId,
    string ProveedorCodigo,
    string RazonSocial,
    string? Cuit,
    Guid DepositoId,
    string? Atencion,
    bool CuentaCorriente,
    string? ClaseComprobante,
    string? CuentaContable,
    string? Transporte,
    string Moneda,
    decimal? Cotizacion,
    bool MueveStock,
    bool DiscriminaIva,
    decimal DescuentoPorcentaje,
    decimal Neto,
    decimal Exento,
    decimal Iva,
    decimal ImpuestosInternos,
    decimal PercepcionIva,
    decimal PercepcionIibb,
    decimal Otros,
    decimal Total,
    decimal TotalPesos,
    Guid? ComprobanteAsociadoId,
    string? Observaciones,
    bool Anulado,
    string? MotivoAnulacion,
    string? AnuladoPor,
    DateTimeOffset? AnuladoEn,
    IReadOnlyList<ItemCompraDto> Items);

public sealed record CompraResumenDto(
    Guid Id,
    string Tipo,
    string Nombre,
    string NumeroCompleto,
    DateOnly Fecha,
    DateOnly? Vence,
    string ProveedorCodigo,
    string RazonSocial,
    string? ClaseComprobante,
    string Moneda,
    decimal Neto,
    decimal Iva,
    decimal Total,
    decimal TotalPesos,
    string Estado,
    string Usuario);

/// <param name="Tipo">Vacío: facturas y notas (todo menos las órdenes de compra).</param>
/// <param name="Texto">Razón social (parte), código exacto del proveedor o número.</param>
/// <param name="Pendientes">Órdenes de compra: solo las que esperan mercadería.</param>
public sealed record FiltroComprasDto(string? Tipo = null, DateOnly? Desde = null, DateOnly? Hasta = null, string? Texto = null, Guid? ProveedorId = null,
    bool Pendientes = false, bool Anulados = false);

/// <param name="Saldo">En pesos, lo que se le debe.</param>
public sealed record SaldoProveedorDto(decimal Saldo, decimal? LimiteCredito);
