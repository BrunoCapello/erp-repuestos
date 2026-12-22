using ErpRepuestos.Contratos.Ventas;

namespace ErpRepuestos.Contratos.Tesoreria;

/// <summary>Algo que el cliente debe, o que se le debe al proveedor (en negativo, a favor), en su cuenta corriente.</summary>
/// <param name="Origen">"Comprobante", "Recibo" (lo que un recibo o un pago dejó a cuenta), "Cheque" o "ChequePropio" (rechazados). Con el Id identifica la partida.</param>
/// <param name="Tipo">Abreviatura: "FA", "NCB", "R", "CHR", "RE"...</param>
/// <param name="Pagado">Lo ya aplicado, con descuentos.</param>
/// <param name="Deuda">Total menos pagado. Negativo: crédito a favor del cliente.</param>
/// <param name="DiasVencido">Días desde el vencimiento; negativo si todavía no venció. Vacío: no vence.</param>
/// <param name="Informativo">Remitos sin facturar: se muestran si se pide, pero no suman ni se pagan.</param>
public sealed record PartidaDto(
    string Origen,
    Guid Id,
    string Tipo,
    string Nombre,
    string Numero,
    DateOnly Fecha,
    DateOnly? Vencimiento,
    decimal Total,
    decimal Pagado,
    decimal Deuda,
    int? DiasVencido,
    string? Clase = null,
    bool Informativo = false);

/// <summary>Un cheque del cliente, o dado al proveedor, que todavía no se cobró.</summary>
public sealed record ChequeCuentaDto(Guid Id, string Banco, string Numero, DateOnly FechaIngreso, DateOnly FechaCheque, decimal Importe, string Estado);

/// <param name="DiasPonderados">Promedio de días al vencimiento, pesado por la deuda. Negativo: vencido.</param>
/// <param name="TotalDeuda">Comprobantes + cheques sin cobrar.</param>
/// <param name="Disponible">Límite menos total deuda y lo que falta facturar. Vacío: sin límite.</param>
/// <param name="SinFacturar">Notas de pedido y remitos sin facturar: no son deuda, pero ocupan límite.</param>
public sealed record CuentaCorrienteDto(
    Guid TitularId,
    string Codigo,
    string RazonSocial,
    string? Cuit,
    string? Telefono,
    bool TieneCuentaCorriente,
    IReadOnlyList<PartidaDto> Partidas,
    IReadOnlyList<ChequeCuentaDto> Cheques,
    decimal TotalComprobantes,
    decimal TotalCheques,
    decimal TotalDeuda,
    decimal? LimiteCredito,
    decimal? Disponible,
    decimal? DiasPonderados,
    decimal SinFacturar = 0);

/// <param name="Movimiento">"Factura", "Recibo", "Cheque rechazado"...</param>
public sealed record MovimientoCuentaDto(
    DateOnly Fecha,
    DateTimeOffset RegistradoEn,
    string Movimiento,
    string Comprobante,
    string Moneda,
    decimal? Cotizacion,
    decimal Debe,
    decimal Haber,
    decimal Saldo);

public sealed record MovimientosCuentaDto(
    decimal SaldoInicial, IReadOnlyList<MovimientoCuentaDto> Movimientos, decimal TotalDebe, decimal TotalHaber, decimal SaldoFinal);

/// <summary>Cuánto se paga de una partida (negativo para usar un crédito).</summary>
/// <param name="Descuento">Descuento por pago: también baja la deuda.</param>
public sealed record AplicacionDto(string Origen, Guid Id, decimal Importe, decimal Descuento = 0);

/// <summary>Lo que los pagos superen a lo aplicado queda a cuenta.</summary>
public sealed record NuevoReciboDto(
    Guid TitularId,
    IReadOnlyList<AplicacionDto> Aplicaciones,
    IReadOnlyList<NuevoPagoDto> Pagos,
    DateOnly? Fecha = null,
    string? Cobrador = null,
    string? Observaciones = null);

/// <param name="Importe">Lo que se canceló con este recibo o pago.</param>
/// <param name="Total">El total del comprobante.</param>
public sealed record AplicacionReciboDto(string Comprobante, decimal Importe, decimal Descuento, decimal Total = 0);

/// <param name="Ponderado">Solo en los pagos: a cuántos días del vencimiento se pagó, en promedio (negativo: antes).</param>
public sealed record ReciboDto(
    Guid Id,
    string NumeroCompleto,
    DateOnly Fecha,
    DateTimeOffset RegistradoEn,
    string Usuario,
    string? Cobrador,
    Guid TitularId,
    string Codigo,
    string RazonSocial,
    string? Cuit,
    decimal Total,
    decimal Descuento,
    decimal ACuenta,
    string? Observaciones,
    bool Anulado,
    string? MotivoAnulacion,
    string? AnuladoPor,
    DateTimeOffset? AnuladoEn,
    IReadOnlyList<AplicacionReciboDto> Aplicaciones,
    IReadOnlyList<PagoComprobanteDto> Pagos,
    decimal? Ponderado = null);

public sealed record ReciboResumenDto(
    Guid Id,
    string NumeroCompleto,
    DateOnly Fecha,
    string Codigo,
    string RazonSocial,
    string? Cobrador,
    decimal Efectivo,
    decimal Dolares,
    decimal Tarjeta,
    decimal Transferencia,
    decimal Cheque,
    decimal Retencion,
    decimal Total,
    decimal Descuento,
    bool Anulado,
    decimal ChequePropio = 0,
    string? Usuario = null,
    decimal? Ponderado = null);

/// <summary>Filtros de las planillas de cobros y de pagos.</summary>
/// <param name="Codigo">Código exacto del cliente o del proveedor.</param>
/// <param name="RazonSocial">Una parte.</param>
/// <param name="Cuit">Una parte, con o sin guiones.</param>
/// <param name="Numero">Número del recibo o del pago, sin el punto de venta.</param>
public sealed record FiltroRecibosDto(DateOnly? Desde = null, DateOnly? Hasta = null, string? Codigo = null, bool Anulados = false,
    string? RazonSocial = null, string? Cuit = null, long? Numero = null);

/// <summary>La deuda de un cliente por antigüedad del vencimiento.</summary>
/// <param name="AFavor">Créditos sin aplicar (en negativo).</param>
/// <param name="VenceEn7Dias">La parte de lo que está por vencer que vence hoy o en los próximos 7 días.</param>
public sealed record DeudaDto(
    Guid TitularId,
    string Codigo,
    string RazonSocial,
    string? Telefono,
    string? Vendedor,
    decimal PorVencer,
    decimal Hasta30,
    decimal Hasta60,
    decimal Hasta90,
    decimal Mas90,
    decimal AFavor,
    decimal Saldo,
    DateOnly? UltimoCobro,
    decimal VenceEn7Dias = 0);
