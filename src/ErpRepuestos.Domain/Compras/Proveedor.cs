using ErpRepuestos.Domain.Clientes;
using ErpRepuestos.Domain.Comun;

namespace ErpRepuestos.Domain.Compras;

/// <summary>
/// Un proveedor. El <see cref="Codigo"/> es texto para respetar los ceros adelante, igual que en clientes.
/// Lo de compras (plazo, bonificación, transporte) son valores que las pantallas proponen y se pueden cambiar en cada comprobante.
/// </summary>
public class Proveedor : Entidad, ITitular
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

    /// <summary>Valor numérico del código, para ordenar y calcular el próximo. No es único.</summary>
    public long CodigoNumero { get; private set; }

    public required string RazonSocial { get; set; }

    public string? NombreFantasia { get; set; }

    /// <summary>Solo los 11 números, sin guiones.</summary>
    public string? Cuit { get; set; }

    public CondicionIva CondicionIva { get; set; } = CondicionIva.ResponsableInscripto;

    public string? IngresosBrutos { get; set; }

    public string? Direccion { get; set; }

    public string? Localidad { get; set; }

    public string? Provincia { get; set; }

    public string? CodigoPostal { get; set; }

    public string? Telefono { get; set; }

    public string? Fax { get; set; }

    /// <summary>A quién va dirigida la orden de compra ("Atención Sr/Sra").</summary>
    public string? Contacto { get; set; }

    public string? Email { get; set; }

    public string? PaginaWeb { get; set; }

    /// <summary>Si se le compra en cuenta corriente; si no, de contado.</summary>
    public bool CuentaCorriente { get; set; } = true;

    /// <summary>Días para pagarle. Vacío: el plazo general.</summary>
    public int? DiasVencimiento { get; set; }

    /// <summary>Hasta cuánto nos fía. Vacío: sin límite.</summary>
    public decimal? LimiteCredito { get; set; }

    /// <summary>% fijo que descuenta en cada renglón.</summary>
    public decimal Bonificacion { get; set; }

    public string? ClaseComprobante { get; set; }

    public string? Transporte { get; set; }

    /// <summary>Alias o CBU para transferirle.</summary>
    public string? Cbu { get; set; }

    public string? Observaciones { get; set; }
}
