using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Domain.Clientes;
using ErpRepuestos.Domain.Ventas;

namespace ErpRepuestos.Domain.Compras;

public enum TipoCompra
{
    /// <summary>Lo que se le pide al proveedor. No mueve stock ni genera deuda.</summary>
    OrdenCompra = 1,

    /// <summary>Entra la mercadería y queda la deuda con el proveedor.</summary>
    Factura = 2,

    /// <summary>Se le devuelve mercadería, o hace un descuento: baja la deuda.</summary>
    NotaCredito = 3,

    /// <summary>Un cargo (intereses, diferencias de precio): sube la deuda.</summary>
    NotaDebito = 4,
}

public static class TipoCompraExtensiones
{
    public static string Nombre(this TipoCompra tipo) => tipo switch
    {
        TipoCompra.OrdenCompra => "Orden de compra",
        TipoCompra.NotaCredito => "Nota de crédito de proveedor",
        TipoCompra.NotaDebito => "Nota de débito de proveedor",
        _ => "Factura de proveedor",
    };

    /// <summary>OC, FA, FB, FC, NCA, NDA... como en el sistema anterior.</summary>
    public static string Abreviatura(this TipoCompra tipo, string letra) => tipo switch
    {
        TipoCompra.OrdenCompra => "OC",
        TipoCompra.NotaCredito => "NC" + letra,
        TipoCompra.NotaDebito => "ND" + letra,
        _ => "F" + letra,
    };
}

/// <summary>
/// Orden de compra, o factura, nota de crédito o de débito recibida de un proveedor. Los datos del proveedor se copian.
/// Los importes van en la <see cref="Moneda"/> del comprobante; lo que va a la cuenta corriente, siempre en pesos.
/// En las notas de crédito, las cantidades y los importes van en negativo.
/// </summary>
public class ComprobanteCompra
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Circuito Circuito { get; set; }

    public TipoCompra Tipo { get; set; }

    /// <summary>A, B, C o M: la que trae impresa. En la orden de compra, "X".</summary>
    public required string Letra { get; set; }

    /// <summary>Punto de venta y número del proveedor. En la orden de compra, numeración propia con punto 0.</summary>
    public int PuntoVenta { get; set; }

    public long Numero { get; set; }

    public DateOnly Fecha { get; set; }

    /// <summary>Cuándo llegó.</summary>
    public DateOnly? FechaRecepcion { get; set; }

    public DateOnly? FechaVencimiento { get; set; }

    /// <summary>Orden de compra: fecha prevista de entrega.</summary>
    public DateOnly? FechaEntrega { get; set; }

    /// <summary>En qué mes se computa el IVA (puede ser posterior a la fecha de la factura).</summary>
    public DateOnly? FechaImputable { get; set; }

    public DateTimeOffset RegistradoEn { get; set; }

    /// <summary>Quién lo cargó ("Responsable").</summary>
    public required string Usuario { get; set; }

    public Guid ProveedorId { get; set; }

    public required string ProveedorCodigo { get; set; }

    public required string RazonSocial { get; set; }

    public string? Cuit { get; set; }

    public CondicionIva CondicionIva { get; set; }

    public Guid DepositoId { get; set; }

    public string? Atencion { get; set; }

    /// <summary>false: de contado. Igual pasa por la cuenta del proveedor, y se paga en el momento.</summary>
    public bool CuentaCorriente { get; set; }

    public string? ClaseComprobante { get; set; }

    public string? CuentaContable { get; set; }

    public string? Transporte { get; set; }

    public Moneda Moneda { get; set; } = Moneda.Pesos;

    /// <summary>Pesos por dólar, si es en dólares ("cotización pactada").</summary>
    public decimal? Cotizacion { get; set; }

    /// <summary>Si los artículos entran (o salen, en una devolución). No, si es solo una diferencia de precio.</summary>
    public bool MueveStock { get; set; }

    public decimal DescuentoPorcentaje { get; set; }

    /// <summary>Gravado, sin IVA.</summary>
    public decimal Neto { get; set; }

    public decimal Exento { get; set; }

    public decimal Iva { get; set; }

    public decimal ImpuestosInternos { get; set; }

    public decimal PercepcionIva { get; set; }

    public decimal PercepcionIibb { get; set; }

    /// <summary>Otros tributos o la diferencia de centavos con el papel.</summary>
    public decimal Otros { get; set; }

    public decimal Total { get; set; }

    /// <summary>En pesos: lo que suma (o resta) a la deuda con el proveedor.</summary>
    public decimal ImporteCuentaCorriente { get; set; }

    /// <summary>En una nota, la factura que corrige.</summary>
    public Guid? ComprobanteAsociadoId { get; set; }

    public string? Observaciones { get; set; }

    /// <summary>En una orden de compra recibida en parte: lo que faltaba ya no se espera.</summary>
    public bool Anulado { get; set; }

    public string? MotivoAnulacion { get; set; }

    public string? AnuladoPor { get; set; }

    public DateTimeOffset? AnuladoEn { get; set; }

    public List<ItemCompra> Items { get; set; } = [];

    public string NumeroCompleto => FormatoNumero(Tipo, Letra, PuntoVenta, Numero);

    /// <summary>Pesos por cada unidad de la moneda del comprobante.</summary>
    public decimal Cambio => Moneda == Moneda.Dolares ? Cotizacion ?? 0 : 1;

    public static string FormatoNumero(TipoCompra tipo, string letra, int puntoVenta, long numero) =>
        tipo == TipoCompra.OrdenCompra ? $"{tipo.Abreviatura(letra)} {numero:00000000}" : $"{tipo.Abreviatura(letra)} {puntoVenta:0000}-{numero:00000000}";
}

public class ItemCompra
{
    public long Id { get; set; }

    public Guid ComprobanteId { get; set; }

    public ComprobanteCompra? Comprobante { get; set; }

    public int Linea { get; set; }

    /// <summary>Vacío: un gasto o servicio escrito a mano (flete, luz, combustible).</summary>
    public Guid? ArticuloId { get; set; }

    public string? Codigo { get; set; }

    public required string Descripcion { get; set; }

    public decimal Cantidad { get; set; }

    /// <summary>Sin IVA si el comprobante lo discrimina.</summary>
    public decimal PrecioUnitario { get; set; }

    /// <summary>El costo que tenía el artículo al cargarlo, en la moneda del comprobante.</summary>
    public decimal? PrecioAnterior { get; set; }

    public decimal Bonificacion { get; set; }

    /// <summary>21, 10,5, 27 o 0 (exento).</summary>
    public decimal PorcentajeIva { get; set; }

    public decimal Total { get; set; }

    /// <summary>Este precio pasa a ser el costo del artículo.</summary>
    public bool ActualizaCosto { get; set; }

    /// <summary>En pesos, con bonificación y descuento: lo que costó de verdad cada unidad.</summary>
    public decimal CostoPesos { get; set; }

    /// <summary>En una factura: el renglón de la orden de compra que llega.</summary>
    public long? ItemOrdenId { get; set; }

    /// <summary>En una orden de compra: cuánto llegó.</summary>
    public decimal CantidadRecibida { get; set; }

    /// <summary>En una orden de compra: lo que falta llegar.</summary>
    public decimal Pendiente => Math.Max(0, Cantidad - CantidadRecibida);
}

public sealed record RenglonCompra(decimal Cantidad, decimal PrecioUnitario, decimal Bonificacion, decimal PorcentajeIva);

/// <summary>Lo gravado a una alícuota.</summary>
public sealed record IvaCompra(decimal Porcentaje, decimal Neto, decimal Iva);

public sealed record TotalesCompra(IReadOnlyList<decimal> Renglones, decimal Subtotal, decimal Descuento, decimal Neto, decimal Exento, IReadOnlyList<IvaCompra> Alicuotas, decimal Iva, decimal Total);

/// <summary>Los importes de una compra. La usan la API al grabar y la pantalla mientras se carga, así dan lo mismo.</summary>
public static class CalculadoraCompra
{
    public static IReadOnlyList<decimal> Alicuotas { get; } = [21m, 10.5m, 27m, 0m];

    /// <summary>Solo en A y M viene el IVA aparte; en B, C y en negro el precio ya es final.</summary>
    public static bool DiscriminaIva(Circuito circuito, string letra) => circuito == Circuito.Blanco && letra is ("A" or "M" or "X");

    /// <param name="aparte">Impuestos internos, percepciones y otros: se suman al total tal cual.</param>
    public static TotalesCompra Calcular(bool discriminaIva, IReadOnlyList<RenglonCompra> renglones, decimal descuentoPorcentaje, decimal aparte = 0)
    {
        var factor = 1 - descuentoPorcentaje / 100m;
        var totales = renglones.Select(r => CalculadoraComprobante.Redondear(r.Cantidad * r.PrecioUnitario * (1 - r.Bonificacion / 100m))).ToList();
        var subtotal = totales.Sum();
        var porAlicuota = renglones.Zip(totales).GroupBy(x => discriminaIva ? x.First.PorcentajeIva : 0)
            .OrderByDescending(g => g.Key)
            .Select(g =>
            {
                var neto = CalculadoraComprobante.Redondear(g.Sum(x => x.Second) * factor);
                return new IvaCompra(g.Key, neto, CalculadoraComprobante.Redondear(neto * g.Key / 100m));
            })
            .ToList();
        var exento = porAlicuota.Where(a => a.Porcentaje == 0).Sum(a => a.Neto);
        var gravado = porAlicuota.Where(a => a.Porcentaje != 0).ToList();
        var netoTotal = gravado.Sum(a => a.Neto);
        var iva = gravado.Sum(a => a.Iva);
        return new TotalesCompra(totales, subtotal, subtotal - netoTotal - exento, netoTotal, exento, gravado, iva, netoTotal + exento + iva + aparte);
    }

    /// <summary>Costo promedio ponderado después de que entran unidades. Con stock en cero o negativo, manda la compra nueva.</summary>
    /// <param name="cantidad">Negativa para sacar una compra anulada.</param>
    public static decimal? Promedio(decimal stockAnterior, decimal? promedioAnterior, decimal cantidad, decimal costo)
    {
        var stock = stockAnterior + cantidad;
        if (stock <= 0)
        {
            return cantidad > 0 ? Math.Round(costo, 4) : promedioAnterior;
        }

        var previo = Math.Max(stockAnterior, 0);
        if (cantidad > 0)
        {
            return Math.Round((previo * (promedioAnterior ?? costo) + cantidad * costo) / (previo + cantidad), 4, MidpointRounding.AwayFromZero);
        }

        var promedio = Math.Round((stockAnterior * (promedioAnterior ?? costo) + cantidad * costo) / stock, 4, MidpointRounding.AwayFromZero);
        return promedio > 0 ? promedio : promedioAnterior;
    }
}
