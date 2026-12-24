using ErpRepuestos.Domain.Ventas;

namespace ErpRepuestos.Domain.Tesoreria;

/// <summary>Dónde está un cheque.</summary>
public enum EstadoCheque
{
    /// <summary>De terceros, en la empresa: se puede depositar o entregar a un proveedor.</summary>
    EnCartera = 1,

    Depositado = 2,

    /// <summary>Entregado a un proveedor.</summary>
    Entregado = 3,

    Rechazado = 4,

    /// <summary>Se anuló el cobro con el que había entrado.</summary>
    Anulado = 5,
}

/// <summary>
/// Un cheque de terceros: entra con el cobro de una factura o con un recibo y queda en cartera hasta que se deposita
/// o se entrega.
/// </summary>
public class Cheque
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Circuito Circuito { get; set; }

    public EstadoCheque Estado { get; set; } = EstadoCheque.EnCartera;

    public required string Banco { get; set; }

    /// <summary>El número del banco, 3 cifras. null: no se sabe.</summary>
    public string? CodigoBanco { get; set; }

    public string? Sucursal { get; set; }

    public string? CodigoSucursal { get; set; }

    public required string Numero { get; set; }

    public string NumeroCompleto => NumeroCheque.Completo(CodigoBanco, CodigoSucursal, Numero);

    public decimal Importe { get; set; }

    public DateOnly FechaIngreso { get; set; }

    /// <summary>Desde cuándo se puede cobrar.</summary>
    public DateOnly FechaCheque { get; set; }

    /// <summary>Cuándo se acredita si se deposita.</summary>
    public DateOnly? FechaClearing { get; set; }

    /// <summary>El cheque es del mismo cliente que lo entregó (no lo recibió de otro).</summary>
    public bool DelCliente { get; set; }

    public bool Electronico { get; set; }

    public string? CodigoElectronico { get; set; }

    public bool NoALaOrden { get; set; }

    public bool Cruzado { get; set; }

    /// <summary>Del firmante.</summary>
    public string? Cuit { get; set; }

    public string? NumeroCuenta { get; set; }

    public string? Titular { get; set; }

    public Guid ClienteId { get; set; }

    public required string ClienteCodigo { get; set; }

    public required string RazonSocial { get; set; }

    /// <summary>Con qué entró: la factura cobrada en el momento o el recibo.</summary>
    public Guid? ComprobanteId { get; set; }

    public Guid? ReciboId { get; set; }

    public string? Observaciones { get; set; }

    /// <summary>Vino en cartera del sistema anterior: con qué se lo reconoce si se vuelve a importar.</summary>
    public string? ClaveOrigen { get; set; }

    /// <summary>Cuenta donde se depositó.</summary>
    public Guid? CuentaBancariaId { get; set; }

    /// <summary>Cuándo salió de la cartera.</summary>
    public DateOnly? FechaEgreso { get; set; }

    /// <summary>Si se entregó en un pago: a quién y con cuál. Si vuelve rechazado, se le debe de nuevo.</summary>
    public Guid? ProveedorId { get; set; }

    public Guid? PagoId { get; set; }

    /// <summary>La cuenta o el proveedor al que fue.</summary>
    public string? Destino { get; set; }

    /// <summary>Al rechazarse, el importe vuelve a ser deuda del cliente (se cobra como otra partida de su cuenta).</summary>
    public DateOnly? FechaRechazo { get; set; }

    public string? MotivoRechazo { get; set; }

    /// <summary>Quién lo rechazó (el banco donde se depositó o el proveedor que lo devolvió).</summary>
    public string? EntidadRechazo { get; set; }

    /// <summary>De pago diferido: se cobra después del día en que entró.</summary>
    public bool Diferido => FechaCheque > FechaIngreso;
}
