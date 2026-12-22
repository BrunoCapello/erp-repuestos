using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Domain.Comun;

namespace ErpRepuestos.Domain.Clientes;

/// <summary>
/// Un cliente. Se identifica ante el usuario por <see cref="Codigo"/>, que se guarda como texto para respetar los
/// ceros adelante (los migrados conservan el suyo tal cual).
/// Cada cliente compra con una sola lista (pública o mayorista) más su descuento y su recargo, que quedan
/// cargados hasta que se cambien: el precio de cada línea es el de su lista con esos ajustes.
/// </summary>
public class Cliente : Entidad
{
    private string codigo = "";

    /// <summary>Solo dígitos. Al asignarlo se recalcula <see cref="CodigoNumero"/>.</summary>
    public string Codigo
    {
        get => codigo;
        set
        {
            codigo = value;
            CodigoNumero = CodigoVisible.Numero(value);
        }
    }

    /// <summary>Valor numérico del código, para ordenar, filtrar por rango y calcular el próximo. No es único.</summary>
    public long CodigoNumero { get; private set; }

    public required string RazonSocial { get; set; }

    public string? NombreFantasia { get; set; }

    /// <summary>Solo los 11 números, sin guiones. Vacío para consumidores finales sin CUIT.</summary>
    public string? Cuit { get; set; }

    public CondicionIva CondicionIva { get; set; } = CondicionIva.ConsumidorFinal;

    /// <summary>DNI, para los que no tienen CUIT.</summary>
    public string? Documento { get; set; }

    public string? IngresosBrutos { get; set; }

    public string? Direccion { get; set; }

    public string? Localidad { get; set; }

    public string? Provincia { get; set; }

    public string? CodigoPostal { get; set; }

    public string? Telefono { get; set; }

    public string? Email { get; set; }

    public ListaPrecio Lista { get; set; } = ListaPrecio.Publico;

    /// <summary>% que se descuenta sobre el precio de su lista (ej. 15 = 15 %).</summary>
    public decimal Descuento { get; set; }

    /// <summary>% que se suma sobre el precio de su lista (ej. por pagar tarde).</summary>
    public decimal Recargo { get; set; }

    /// <summary>Si puede comprar en cuenta corriente.</summary>
    public bool CuentaCorriente { get; set; }

    /// <summary>Hasta cuánto puede deber en cuenta corriente. Vacío: sin límite.</summary>
    public decimal? LimiteCredito { get; set; }

    public string? Observaciones { get; set; }

    /// <summary>Usuario (vendedor) que atiende al cliente; la factura lo propone. Null: el que factura.</summary>
    public string? Vendedor { get; set; }

    /// <summary>Zona de reparto o de venta. Se elige de la tabla auxiliar y se guarda el nombre.</summary>
    public string? Zona { get; set; }

    /// <summary>Con qué transporte se le manda: la factura y la nota de pedido lo proponen.</summary>
    public string? Transporte { get; set; }

    /// <summary>Última compra en el sistema anterior. Lo vendido con este sistema se busca en los comprobantes.</summary>
    public DateOnly? UltimaCompraAnterior { get; set; }

    /// <summary>Coeficiente que se aplica al precio de lista: descuento y recargo, uno después del otro.</summary>
    public decimal Coeficiente => (1 - Descuento / 100m) * (1 + Recargo / 100m);
}

/// <summary>Condición frente al IVA: define la letra de la factura (A para inscriptos; B para el resto).</summary>
public enum CondicionIva
{
    ResponsableInscripto = 1,
    Monotributo = 2,
    ConsumidorFinal = 3,
    Exento = 4,
}
