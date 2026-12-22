using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Domain.Comun;
using ErpRepuestos.Domain.Ventas;

namespace ErpRepuestos.Domain.Tesoreria;

/// <summary>Una cuenta propia: del banco o de una billetera como Mercado Pago.</summary>
public class CuentaBancaria : Entidad
{
    public required string Banco { get; set; }

    public string? Sucursal { get; set; }

    public required string Numero { get; set; }

    /// <summary>Cómo se elige en las pantallas, ej. "Galicia pesos". Las transferencias guardan este nombre.</summary>
    public required string Nombre { get; set; }

    /// <summary>Alias o CBU, para pasárselo a los clientes.</summary>
    public string? Cbu { get; set; }

    public Moneda Moneda { get; set; } = Moneda.Pesos;

    public string? CuentaContable { get; set; }

    /// <summary>Se emiten cheques de esta cuenta.</summary>
    public bool EmiteCheques { get; set; }
}

/// <summary>Un talonario de cheques propios, o el rango de los electrónicos.</summary>
public class Chequera : Entidad
{
    public Guid CuentaBancariaId { get; set; }

    public CuentaBancaria? Cuenta { get; set; }

    public required string Numero { get; set; }

    public long Desde { get; set; }

    public long Hasta { get; set; }

    public bool Electronica { get; set; }

    public long Cantidad => Hasta - Desde + 1;
}

public enum EstadoChequePropio
{
    /// <summary>Entregado, todavía no lo cobraron.</summary>
    Pendiente = 1,

    /// <summary>El banco ya lo debitó.</summary>
    Debitado = 2,

    Rechazado = 3,

    Anulado = 4,
}

/// <summary>Un cheque emitido por la empresa.</summary>
public class ChequePropio
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Circuito Circuito { get; set; }

    public EstadoChequePropio Estado { get; set; } = EstadoChequePropio.Pendiente;

    public Guid CuentaBancariaId { get; set; }

    public CuentaBancaria? Cuenta { get; set; }

    public long Numero { get; set; }

    public decimal Importe { get; set; }

    public DateOnly FechaEmision { get; set; }

    /// <summary>Desde cuándo se puede cobrar.</summary>
    public DateOnly FechaCheque { get; set; }

    public DateOnly? FechaDebito { get; set; }

    /// <summary>A quién se le dio.</summary>
    public required string Destinatario { get; set; }

    /// <summary>Si salió con un pago a proveedor. Si se rechaza, se le debe de nuevo.</summary>
    public Guid? ProveedorId { get; set; }

    public Guid? PagoId { get; set; }

    public bool Electronico { get; set; }

    public string? Observaciones { get; set; }

    public string? MotivoBaja { get; set; }

    public DateOnly? FechaRechazo { get; set; }

    public required string Usuario { get; set; }
}

/// <summary>
/// Un ingreso o egreso cargado a mano en la caja (sin cuenta) o en un banco: gastos, comisiones, saldo inicial, depósitos.
/// Lo que entra o sale por cobros, pagos y cheques no se guarda acá: se lee de esos comprobantes.
/// </summary>
public class MovimientoFondos
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Circuito Circuito { get; set; }

    /// <summary>null: la caja.</summary>
    public Guid? CuentaBancariaId { get; set; }

    public DateOnly Fecha { get; set; }

    public DateTimeOffset RegistradoEn { get; set; }

    public required string Usuario { get; set; }

    public required string Concepto { get; set; }

    public string? Detalle { get; set; }

    public Moneda Moneda { get; set; } = Moneda.Pesos;

    /// <summary>Positivo: entra. Negativo: sale.</summary>
    public decimal Importe { get; set; }

    /// <summary>En un depósito o una extracción, la otra mitad del movimiento: se anulan juntas.</summary>
    public Guid? ContrapartidaId { get; set; }

    public bool Anulado { get; set; }
}
