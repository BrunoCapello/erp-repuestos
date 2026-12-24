using ErpRepuestos.Domain.Ventas;

namespace ErpRepuestos.Domain.Tesoreria;

/// <summary>
/// Cobranza de cuenta corriente. Reparte lo cobrado entre los comprobantes del cliente (las aplicaciones); lo que
/// sobra queda a cuenta y se usa en otro recibo. No se modifica: si estuvo mal, se anula y se hace de nuevo.
/// </summary>
public class Recibo
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Circuito Circuito { get; set; }

    public int PuntoVenta { get; set; }

    public long Numero { get; set; }

    public DateOnly Fecha { get; set; }

    public DateTimeOffset RegistradoEn { get; set; }

    public required string Usuario { get; set; }

    public string? Cobrador { get; set; }

    public Guid ClienteId { get; set; }

    public required string ClienteCodigo { get; set; }

    public required string RazonSocial { get; set; }

    public string? Cuit { get; set; }

    /// <summary>Suma de los medios de pago.</summary>
    public decimal Total { get; set; }

    /// <summary>Descuentos por pago: también bajan la deuda.</summary>
    public decimal Descuento { get; set; }

    /// <summary>Lo cobrado que no se aplicó a ningún comprobante.</summary>
    public decimal ACuenta { get; set; }

    public string? Observaciones { get; set; }

    public bool Anulado { get; set; }

    public string? MotivoAnulacion { get; set; }

    public string? AnuladoPor { get; set; }

    public DateTimeOffset? AnuladoEn { get; set; }

    public List<AplicacionRecibo> Aplicaciones { get; set; } = [];

    public List<PagoRecibo> Pagos { get; set; } = [];

    public string NumeroCompleto => FormatoNumero(PuntoVenta, Numero);

    public static string FormatoNumero(int puntoVenta, long numero) => $"R {puntoVenta:0000}-{numero:00000000}";
}

/// <summary>
/// Cuánto del recibo va a una partida de la cuenta. Positivo: paga una factura, un débito o un cheque rechazado. Negativo: usa un crédito
/// (una nota de crédito o lo que otro recibo dejó a cuenta).
/// </summary>
public class AplicacionRecibo
{
    public long Id { get; set; }

    public Guid ReciboId { get; set; }

    public Recibo? Recibo { get; set; }

    /// <summary>Uno de los cuatro: el comprobante, el recibo del que se usa lo que quedó a cuenta, el cheque rechazado o un saldo del sistema anterior.</summary>
    public Guid? ComprobanteId { get; set; }

    public Guid? ReciboOrigenId { get; set; }

    public Guid? ChequeId { get; set; }

    public Guid? SaldoInicialId { get; set; }

    public decimal Importe { get; set; }

    public decimal Descuento { get; set; }
}

public class PagoRecibo : LineaPago
{
    public long Id { get; set; }

    public Guid ReciboId { get; set; }
}
