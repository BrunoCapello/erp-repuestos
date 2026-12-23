namespace ErpRepuestos.Domain.Ventas;

public enum MedioPago
{
    Efectivo = 1,
    Dolares = 2,
    Tarjeta = 3,
    Transferencia = 4,
    Cheque = 5,
    CuentaCorriente = 6,

    /// <summary>Impuesto que retuvo el que paga (en la venta, la cobranza y el pago a proveedores; no en una devolución).</summary>
    Retencion = 7,

    /// <summary>De una chequera de la empresa (solo en pagos a proveedores).</summary>
    ChequePropio = 8,

    /// <summary>Lo que el cliente tenía a favor en su cuenta, usado para pagar una factura de contado.</summary>
    SaldoAFavor = 9,
}

/// <summary>Un medio de pago con sus datos: lo comparten el cobro de una factura y los recibos.</summary>
public abstract class LineaPago
{
    public MedioPago Medio { get; set; }

    /// <summary>Importe en pesos.</summary>
    public decimal Importe { get; set; }

    /// <summary>Dólares: cantidad de dólares recibidos.</summary>
    public decimal? MontoDolares { get; set; }

    /// <summary>Dólares: cotización con la que se tomaron.</summary>
    public decimal? Cotizacion { get; set; }

    /// <summary>Tarjeta: tarjeta y plan (ej. "Mercado Pago débito"). Transferencia: cuenta donde entró. Cheque: banco. Retención: impuesto.</summary>
    public string? Detalle { get; set; }

    /// <summary>Transferencia: la cuenta propia, si está cargada en Cuentas bancarias.</summary>
    public Guid? CuentaBancariaId { get; set; }

    public int? Cuotas { get; set; }

    /// <summary>Tarjeta: número de cupón del posnet. En una devolución, el cupón de la venta original. Cheque: número. Retención: certificado.</summary>
    public string? Numero { get; set; }

    /// <summary>Cheque: fecha de cobro.</summary>
    public DateOnly? Fecha { get; set; }
}

public static class MedioPagoExtensiones
{
    public static string Nombre(this MedioPago medio) => medio switch
    {
        MedioPago.Dolares => "Dólares (en pesos)",
        MedioPago.CuentaCorriente => "Cuenta corriente",
        MedioPago.Retencion => "Retención",
        MedioPago.ChequePropio => "Cheque propio",
        MedioPago.SaldoAFavor => "Saldo a favor",
        _ => medio.ToString(),
    };
}
