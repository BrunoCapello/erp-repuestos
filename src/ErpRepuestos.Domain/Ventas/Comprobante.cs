using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Domain.Clientes;

namespace ErpRepuestos.Domain.Ventas;

/// <summary>
/// Cómo se está trabajando. Blanco: facturas, notas de crédito y de débito. Negro: presupuestos (no discriminan IVA).
/// Gris: no se hacen comprobantes; solo se consultan los totales de los dos.
/// Se cambia con Ctrl+2 y la clave de cada modo, como en el sistema anterior.
/// </summary>
public enum ModoTrabajo
{
    Blanco = 1,
    Negro = 2,
    Gris = 3,
}

/// <summary>
/// A qué circuito pertenece un comprobante. Cada uno tiene su propia numeración y su propia cuenta corriente.
/// </summary>
public enum Circuito
{
    Blanco = 1,
    Negro = 2,
}

/// <summary>
/// En el circuito negro, la factura es el presupuesto y la nota de crédito es la devolución de un presupuesto.
/// </summary>
public enum TipoComprobante
{
    Factura = 1,
    NotaCredito = 2,
    NotaDebito = 3,

    /// <summary>Lo que el cliente encargó. No cobra ni mueve stock: compromete lo que falta facturar.</summary>
    NotaPedido = 4,

    /// <summary>Mercadería entregada que se factura después. No cobra; el stock lo descuenta la factura.</summary>
    Remito = 5,
}

/// <summary>Contado: se cobra en el momento. Cuenta corriente: el total va a la cuenta del cliente.</summary>
public enum CondicionVenta
{
    Contado = 1,
    CuentaCorriente = 2,
}

public static class TipoComprobanteExtensiones
{
    /// <summary>+1 si suma a lo que debe el cliente (factura, débito), -1 si resta (crédito).</summary>
    public static int Signo(this TipoComprobante tipo) => tipo == TipoComprobante.NotaCredito ? -1 : 1;

    /// <summary>Nombre para mostrar e imprimir.</summary>
    public static string Nombre(this TipoComprobante tipo, Circuito circuito) => (circuito, tipo) switch
    {
        (_, TipoComprobante.NotaPedido) => "Nota de pedido",
        (_, TipoComprobante.Remito) => "Remito",
        (Circuito.Negro, TipoComprobante.Factura) => "Presupuesto",
        (Circuito.Negro, TipoComprobante.NotaCredito) => "Devolución de presupuesto",
        (Circuito.Negro, TipoComprobante.NotaDebito) => "Débito de presupuesto",
        (_, TipoComprobante.NotaCredito) => "Nota de crédito",
        (_, TipoComprobante.NotaDebito) => "Nota de débito",
        _ => "Factura",
    };

    /// <summary>Abreviatura de la numeración, como en el sistema anterior: FA, FB, NCA, NCB, NDA, NDB.</summary>
    public static string Abreviatura(this TipoComprobante tipo, string letra) => tipo switch
    {
        TipoComprobante.NotaCredito => "NC" + letra,
        TipoComprobante.NotaDebito => "ND" + letra,
        TipoComprobante.NotaPedido => "NP",
        TipoComprobante.Remito => "RE",
        _ => "F" + letra,
    };

    /// <summary>Nota de pedido y remito: no cobran ni van a la cuenta corriente; se facturan después.</summary>
    public static bool EsPendienteDeFacturar(this TipoComprobante tipo) => tipo is TipoComprobante.NotaPedido or TipoComprobante.Remito;

    /// <summary>A para responsables inscriptos y monotributistas (RG 5003/2021); B para consumidores finales y exentos.</summary>
    public static string Letra(CondicionIva condicion) => condicion is CondicionIva.ResponsableInscripto or CondicionIva.Monotributo ? "A" : "B";
}

/// <summary>
/// Factura, nota de crédito o de débito (en negro: presupuesto y sus notas). Una vez confirmado no se modifica:
/// si algo estuvo mal se hace una nota de crédito. Los datos del cliente se copian para que el comprobante
/// quede igual aunque después se cambie la ficha del cliente.
/// Los importes de las notas de crédito se guardan en negativo.
/// </summary>
public class Comprobante
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Circuito Circuito { get; set; }

    public TipoComprobante Tipo { get; set; }

    /// <summary>"A" o "B" (en nota de pedido y remito, la del cliente, para calcular los precios).</summary>
    public required string Letra { get; set; }

    public int PuntoVenta { get; set; }

    public long Numero { get; set; }

    public DateOnly Fecha { get; set; }

    public DateTimeOffset RegistradoEn { get; set; }

    /// <summary>Usuario que lo cargó.</summary>
    public required string Usuario { get; set; }

    /// <summary>Vendedor al que se le cuenta la venta (para comisiones). Por defecto, el que lo cargó.</summary>
    public required string Vendedor { get; set; }

    public Guid ClienteId { get; set; }

    public required string ClienteCodigo { get; set; }

    public required string RazonSocial { get; set; }

    public string? Cuit { get; set; }

    public CondicionIva CondicionIva { get; set; }

    public string? Direccion { get; set; }

    public ListaPrecio Lista { get; set; }

    public Guid DepositoId { get; set; }

    /// <summary>Descuento general sobre el subtotal (%), además de la bonificación de cada ítem.</summary>
    public decimal DescuentoPorcentaje { get; set; }

    /// <summary>
    /// El mismo descuento general cuando se cargó en pesos, como se ve en pantalla. 0: se cargó en %.
    /// <see cref="DescuentoPorcentaje"/> guarda siempre su equivalente, que es el que usan los listados.
    /// </summary>
    public decimal DescuentoImporte { get; set; }

    /// <summary>Total sin IVA, ya con bonificaciones y descuento.</summary>
    public decimal Neto { get; set; }

    public decimal Iva21 { get; set; }

    public decimal Iva105 { get; set; }

    /// <summary>Importe de artículos exentos de IVA.</summary>
    public decimal Exento { get; set; }

    public decimal Total { get; set; }

    /// <summary>Parte del total que queda en la cuenta corriente del cliente (lo que no se cobró en el momento).</summary>
    public decimal ImporteCuentaCorriente { get; set; }

    /// <summary>Para notas de crédito y débito: el comprobante al que corrigen.</summary>
    public Guid? ComprobanteAsociadoId { get; set; }

    public string? Observaciones { get; set; }

    /// <summary>Código de autorización de ARCA. Vacío: no se autorizó.</summary>
    public string? Cae { get; set; }

    /// <summary>
    /// ARCA no contestó al confirmarlo: el CAE se pide solo más tarde. Mientras tanto, los siguientes de la misma numeración
    /// también esperan, porque ARCA los autoriza en orden.
    /// </summary>
    public bool CaePendiente { get; set; }

    /// <summary>Por qué no tiene CAE todavía, o el aviso que dio ARCA al autorizarlo.</summary>
    public string? MensajeArca { get; set; }

    public CondicionVenta CondicionVenta { get; set; } = CondicionVenta.Contado;

    /// <summary>Flete como se ve en pantalla; está sumado al neto gravado al 21 % y al total.</summary>
    public decimal Flete { get; set; }

    public DateOnly? FechaVencimiento { get; set; }

    /// <summary>Cantidad de bultos (remito).</summary>
    public int? Bultos { get; set; }

    /// <summary>
    /// "Valida cuenta corriente": si está, no se graba cuando el cliente supera su límite de crédito. Queda guardado
    /// para saber qué comprobantes se hicieron sin el control.
    /// </summary>
    public bool ValidaCuentaCorriente { get; set; } = true;

    /// <summary>Qué parte del total de un pedido o remito falta facturar, en proporción al importe de cada renglón.</summary>
    public static decimal ParteSinFacturar(decimal total, IEnumerable<(decimal Cantidad, decimal Facturada, decimal Neto)> renglones)
    {
        decimal neto = 0, falta = 0;
        foreach (var r in renglones)
        {
            neto += r.Neto;
            falta += r.Neto * Math.Max(0, r.Cantidad - r.Facturada) / r.Cantidad;
        }

        return neto == 0 ? total : Math.Round(total * falta / neto, 2);
    }

    /// <summary>Moneda en la que se mostró el comprobante. Los importes se guardan siempre en pesos.</summary>
    public Moneda Moneda { get; set; } = Moneda.Pesos;

    /// <summary>Cotización del dólar usada cuando el comprobante va en dólares.</summary>
    public decimal? Cotizacion { get; set; }

    /// <summary>Clase del comprobante (ej. "Bienes de cambio"). Sale de las tablas auxiliares.</summary>
    public string? ClaseComprobante { get; set; }

    /// <summary>Cuenta contable de la venta (ej. "Ventas").</summary>
    public string? CuentaContable { get; set; }

    public string? Transporte { get; set; }

    /// <summary>Suma de los impuestos internos de los renglones; ya está en el total.</summary>
    public decimal ImpuestosInternos { get; set; }

    /// <summary>"Otras cuentas": importes que se suman aparte de los artículos, cada uno a su cuenta.</summary>
    public List<OtraCuenta> OtrasCuentas { get; set; } = [];

    public List<CampoDinamico> CamposDinamicos { get; set; } = [];

    /// <summary>Nota de pedido: para cuándo se prometió.</summary>
    public DateOnly? FechaEntrega { get; set; }

    /// <summary>Nota de pedido: 1 es lo más urgente.</summary>
    public int? Prioridad { get; set; }

    /// <summary>Nota de pedido o remito anulado: lo que faltaba facturar ya no queda pendiente.</summary>
    public bool Anulado { get; set; }

    /// <summary>Por qué se anuló, quién y cuándo.</summary>
    public string? MotivoAnulacion { get; set; }

    public string? AnuladoPor { get; set; }

    public DateTimeOffset? AnuladoEn { get; set; }

    public DateOnly? CaeVencimiento { get; set; }

    public List<ItemComprobante> Items { get; set; } = [];

    public List<PagoComprobante> Pagos { get; set; } = [];

    /// <summary>Ej. "FB 0005-00000123".</summary>
    public string NumeroCompleto => FormatoNumero(Tipo, Letra, PuntoVenta, Numero);

    public static string FormatoNumero(TipoComprobante tipo, string letra, int puntoVenta, long numero) =>
        $"{tipo.Abreviatura(letra)} {puntoVenta:0000}-{numero:00000000}";
}

/// <summary>Un importe que va a otra cuenta contable. Como se ve en pantalla (con IVA si los precios van con IVA), gravado al 21 %.</summary>
public class OtraCuenta
{
    public required string Cuenta { get; set; }

    public decimal Importe { get; set; }
}

/// <summary>Un dato propio del comercio cargado en el comprobante (el nombre sale de las tablas auxiliares).</summary>
public class CampoDinamico
{
    public required string Nombre { get; set; }

    public required string Valor { get; set; }
}

public class ItemComprobante
{
    public long Id { get; set; }

    public Guid ComprobanteId { get; set; }

    public int Linea { get; set; }

    /// <summary>Vacío para conceptos que no son artículos (por ejemplo, en una nota de débito).</summary>
    public Guid? ArticuloId { get; set; }

    public string? Codigo { get; set; }

    public required string Descripcion { get; set; }

    /// <summary>En negativo en las notas de crédito.</summary>
    public decimal Cantidad { get; set; }

    /// <summary>Precio unitario sin IVA, antes de la bonificación.</summary>
    public decimal PrecioUnitarioNeto { get; set; }

    /// <summary>Precio de la lista del cliente sin IVA al momento de la venta, para saber cuánto se descontó.</summary>
    public decimal PrecioListaNeto { get; set; }

    /// <summary>Bonificación del ítem (%).</summary>
    public decimal Bonificacion { get; set; }

    public AlicuotaIva AlicuotaIva { get; set; }

    /// <summary>Cantidad × precio × (1 - bonificación), sin IVA y sin el descuento general.</summary>
    public decimal TotalNeto { get; set; }

    /// <summary>Impuestos internos del artículo al momento de la venta (%).</summary>
    public decimal ImpuestoInterno { get; set; }

    /// <summary>Garantía que se dio, en meses.</summary>
    public int? GarantiaMeses { get; set; }

    /// <summary>En una factura: el renglón de la nota de pedido o del remito que factura.</summary>
    public long? ItemOrigenId { get; set; }

    /// <summary>En una nota de pedido o un remito: cuánto de este renglón ya se facturó.</summary>
    public decimal CantidadFacturada { get; set; }

    /// <summary>
    /// Lo que se puede facturar de este renglón. En la nota de pedido arranca en 0 y se carga en la planilla de notas de
    /// pedido cuando se prepara (pidió 10, hay 7: 7). En el remito es la cantidad entera.
    /// </summary>
    public decimal CantidadConfirmada { get; set; }

    /// <summary>Confirmado y todavía sin facturar.</summary>
    public decimal Pendiente => CantidadConfirmada - CantidadFacturada;
}

/// <summary>Una parte del cobro del comprobante. En las notas de crédito los importes van en negativo (es una devolución).</summary>
public class PagoComprobante : LineaPago
{
    public long Id { get; set; }

    public Guid ComprobanteId { get; set; }
}

/// <summary>Último número usado de cada serie (circuito, tipo, letra y punto de venta).</summary>
public class Numerador
{
    public Circuito Circuito { get; set; }

    /// <summary>Un <see cref="TipoComprobante"/>, "Recibo" u "OrdenPago".</summary>
    public required string Tipo { get; set; }

    public required string Letra { get; set; }

    public int PuntoVenta { get; set; }

    public long Ultimo { get; set; }
}

/// <summary>Clave para pasar a un modo con Ctrl+2. Se guarda solo el hash.</summary>
public class ClaveModo
{
    public ModoTrabajo Modo { get; set; }

    public required string Hash { get; set; }

    public DateTimeOffset ModificadaEn { get; set; }
}
