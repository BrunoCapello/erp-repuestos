using ErpRepuestos.Domain.Ventas;

namespace ErpRepuestos.Domain.Compras;

/// <summary>
/// Pago a un proveedor ("orden de pago"). Es el espejo del recibo de un cliente: reparte lo pagado entre los
/// comprobantes y lo que sobra queda a cuenta. No se modifica: si estuvo mal, se anula y se hace de nuevo.
/// </summary>
public class PagoProveedor
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Circuito Circuito { get; set; }

    public int PuntoVenta { get; set; }

    public long Numero { get; set; }

    public DateOnly Fecha { get; set; }

    public DateTimeOffset RegistradoEn { get; set; }

    public required string Usuario { get; set; }

    /// <summary>Quién le pagó o quién lo recibió.</summary>
    public string? Responsable { get; set; }

    public Guid ProveedorId { get; set; }

    public required string ProveedorCodigo { get; set; }

    public required string RazonSocial { get; set; }

    public string? Cuit { get; set; }

    /// <summary>Suma de los medios de pago.</summary>
    public decimal Total { get; set; }

    /// <summary>Descuentos que hizo el proveedor por el pago: también bajan la deuda.</summary>
    public decimal Descuento { get; set; }

    /// <summary>Lo pagado que no se aplicó a ningún comprobante.</summary>
    public decimal ACuenta { get; set; }

    public string? Observaciones { get; set; }

    public bool Anulado { get; set; }

    public string? MotivoAnulacion { get; set; }

    public string? AnuladoPor { get; set; }

    public DateTimeOffset? AnuladoEn { get; set; }

    public List<AplicacionPago> Aplicaciones { get; set; } = [];

    public List<MedioPagoProveedor> Medios { get; set; } = [];

    /// <summary>
    /// A cuántos días del vencimiento se pagó, en promedio ponderado por importe. Negativo: antes de vencer. Son los días
    /// entre el vencimiento de cada comprobante y el pago, más los que tardan en cobrarse los cheques entregados.
    /// Null: no se aplicó a ningún comprobante ni se dieron cheques.
    /// </summary>
    /// <param name="vencimientos">El vencimiento de cada comprobante de compra o saldo inicial.</param>
    public decimal? DiasPonderados(IReadOnlyDictionary<Guid, DateOnly> vencimientos)
    {
        var pagados = Aplicaciones.Where(a => (a.CompraId ?? a.SaldoInicialId) is not null)
            .Select(a => (Importe: a.Importe + a.Descuento, Dias: Fecha.DayNumber - vencimientos[(a.CompraId ?? a.SaldoInicialId)!.Value].DayNumber)).ToList();
        var cheques = Medios.Where(m => (m.Medio is MedioPago.Cheque or MedioPago.ChequePropio) && m.Fecha is not null).ToList();
        if (pagados.Count == 0 && cheques.Count == 0)
        {
            return null;
        }

        var suma = pagados.Sum(a => a.Importe);
        var hastaElPago = suma == 0 ? 0 : pagados.Sum(a => a.Importe * a.Dias) / suma;
        var hastaElCheque = Total == 0 ? 0 : cheques.Sum(m => m.Importe * (m.Fecha!.Value.DayNumber - Fecha.DayNumber)) / Total;
        return Math.Round(hastaElPago + hastaElCheque, 2, MidpointRounding.AwayFromZero);
    }

    public string NumeroCompleto => FormatoNumero(PuntoVenta, Numero);

    public static string FormatoNumero(int puntoVenta, long numero) => $"OP {puntoVenta:0000}-{numero:00000000}";
}

/// <summary>
/// Cuánto del pago va a una partida de la cuenta. Positivo: paga una factura, un débito o un cheque rechazado.
/// Negativo: usa un crédito (una nota de crédito o lo que otro pago dejó a cuenta).
/// </summary>
public class AplicacionPago
{
    public long Id { get; set; }

    public Guid PagoId { get; set; }

    public PagoProveedor? Pago { get; set; }

    /// <summary>Uno de los cinco: el comprobante, el pago del que se usa lo que quedó a cuenta, el cheque que se le dio y volvió rechazado o un saldo del sistema anterior.</summary>
    public Guid? CompraId { get; set; }

    public Guid? PagoOrigenId { get; set; }

    public Guid? ChequeId { get; set; }

    public Guid? ChequePropioId { get; set; }

    public Guid? SaldoInicialId { get; set; }

    public decimal Importe { get; set; }

    public decimal Descuento { get; set; }
}

public class MedioPagoProveedor : LineaPago
{
    public long Id { get; set; }

    public Guid PagoId { get; set; }

    /// <summary>El cheque de terceros que salió de la cartera.</summary>
    public Guid? ChequeId { get; set; }

    public Guid? ChequePropioId { get; set; }
}
