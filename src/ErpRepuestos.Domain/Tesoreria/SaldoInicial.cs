using ErpRepuestos.Domain.Ventas;

namespace ErpRepuestos.Domain.Tesoreria;

/// <summary>
/// Un comprobante del sistema anterior que quedó sin saldar (o un crédito a favor, en negativo). Es solo lo que falta pagar: aparece en la
/// cuenta corriente y se cobra o se paga como cualquier otro, pero no cuenta como venta ni como compra ni entra en el libro IVA.
/// </summary>
public class SaldoInicial
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Circuito Circuito { get; set; }

    /// <summary>De quién es la cuenta: un cliente o un proveedor, nunca los dos.</summary>
    public Guid? ClienteId { get; set; }

    public Guid? ProveedorId { get; set; }

    /// <summary>La abreviatura con la que figuraba: "FA", "NCB", "CI"...</summary>
    public required string Tipo { get; set; }

    /// <summary>Ej. "Factura" o "Crédito interno".</summary>
    public required string Nombre { get; set; }

    public required string Numero { get; set; }

    public DateOnly Fecha { get; set; }

    public DateOnly? FechaVencimiento { get; set; }

    /// <summary>Lo que faltaba saldar, en pesos. Negativo: a favor del titular.</summary>
    public decimal Importe { get; set; }

    /// <summary>Con qué se lo reconoce si se vuelve a importar.</summary>
    public required string ClaveOrigen { get; set; }
}
