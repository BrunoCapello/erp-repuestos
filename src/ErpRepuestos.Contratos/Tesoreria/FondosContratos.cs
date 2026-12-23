using ErpRepuestos.Contratos.Ventas;

namespace ErpRepuestos.Contratos.Tesoreria;

/// <param name="Nombre">Cómo se elige en las pantallas, ej. "Galicia pesos".</param>
/// <param name="Moneda">"Pesos" o "Dolares".</param>
public sealed record CuentaBancariaDto(Guid Id, string Nombre, string Banco, string? Sucursal, string Numero, string? Cbu, string Moneda,
    string? CuentaContable, bool EmiteCheques, bool Activa);

/// <param name="Nombre">Vacío: banco y número.</param>
public sealed record GuardarCuentaBancariaDto(string? Nombre, string Banco, string? Sucursal, string Numero, string? Cbu, string Moneda,
    string? CuentaContable, bool EmiteCheques, bool Activa = true);

/// <param name="Proximo">El primer número libre. Vacío: se terminó.</param>
public sealed record ChequeraDto(Guid Id, Guid CuentaId, string Cuenta, string Numero, long Desde, long Hasta, long Cantidad, long Disponibles, long? Proximo,
    bool Electronica, bool Activa);

public sealed record GuardarChequeraDto(Guid CuentaId, string Numero, long Desde, long Hasta, bool Electronica, bool Activa = true);

/// <summary>Un cheque de terceros.</summary>
/// <param name="Destino">Dónde se depositó o a qué proveedor se entregó.</param>
/// <param name="NumeroCompleto">Banco-sucursal-número. Solo el número si no se conocen los otros dos.</param>
public sealed record ChequeDto(
    Guid Id,
    string Estado,
    string Banco,
    string Numero,
    decimal Importe,
    DateOnly FechaIngreso,
    DateOnly FechaCheque,
    bool Diferido,
    Guid ClienteId,
    string ClienteCodigo,
    string RazonSocial,
    DatosChequeDto Datos,
    string? Origen,
    DateOnly? FechaEgreso,
    string? Destino,
    DateOnly? FechaRechazo,
    string? MotivoRechazo,
    string? EntidadRechazo,
    string? Observaciones,
    string NumeroCompleto = "");

/// <param name="Estado">"EnCartera", "Depositado", "Entregado", "Rechazado", "Anulado". Vacío: todos.</param>
/// <param name="PorFecha">Sobre cuál van desde y hasta: "Cheque", "Ingreso", "Clearing", "Egreso" o "Rechazo".</param>
/// <param name="Cliente">Razón social (parte) o código exacto.</param>
/// <param name="Destino">Banco donde se depositó o proveedor (parte).</param>
public sealed record FiltroChequesDto(
    string? Estado = null,
    string? Numero = null,
    string? Cuenta = null,
    string? Banco = null,
    string? Cliente = null,
    string? Destino = null,
    string? PorFecha = null,
    DateOnly? Desde = null,
    DateOnly? Hasta = null,
    bool? Diferido = null,
    bool? Electronico = null);

/// <summary>Lo que se puede corregir de un cheque en cartera. El importe no: es parte del cobro.</summary>
public sealed record GuardarChequeDto(string Banco, string Numero, DateOnly FechaCheque, DatosChequeDto Datos, string? Observaciones = null);

/// <summary>Un cheque que ya estaba antes de usar el sistema: entra a la cartera sin bajar la deuda del cliente.</summary>
public sealed record NuevoChequeDto(Guid ClienteId, decimal Importe, DateOnly? FechaIngreso, GuardarChequeDto Cheque);

public sealed record DepositarChequesDto(IReadOnlyList<Guid> Cheques, Guid CuentaId, DateOnly? Fecha = null);

public sealed record RechazarChequeDto(string? Motivo, DateOnly? Fecha = null, string? Entidad = null, string? Observaciones = null);

/// <param name="Estado">"Pendiente", "Debitado", "Rechazado" o "Anulado".</param>
/// <param name="DePago">Salió con un pago a proveedor: se anula desde ese pago.</param>
public sealed record ChequePropioDto(Guid Id, string Estado, Guid CuentaId, string Cuenta, string Banco, string Numero, decimal Importe, DateOnly FechaEmision,
    DateOnly FechaCheque, DateOnly? FechaDebito, string Destinatario, bool Electronico, string? Observaciones, string? MotivoBaja, bool DePago);

/// <param name="Historicos">true: los que ya se debitaron. false: los pendientes.</param>
/// <param name="PorFecha">"Egreso" o "Cheque".</param>
public sealed record FiltroChequesPropiosDto(
    bool Historicos = false,
    long? NumeroDesde = null,
    long? NumeroHasta = null,
    Guid? CuentaId = null,
    string? Destinatario = null,
    string? PorFecha = null,
    DateOnly? Desde = null,
    DateOnly? Hasta = null,
    bool? Electronico = null,
    bool Rechazados = false,
    bool Anulados = false);

/// <summary>Un cheque emitido sin pago a proveedor (un servicio, un sueldo, o uno anterior al sistema).</summary>
public sealed record NuevoChequePropioDto(Guid CuentaId, long Numero, decimal Importe, DateOnly FechaCheque, string Destinatario,
    DateOnly? FechaEmision = null, bool Electronico = false, string? Observaciones = null);

public sealed record DebitarChequeDto(DateOnly? Fecha = null);

/// <param name="Id">Solo los cargados a mano: son los que se pueden anular acá.</param>
public sealed record MovimientoFondosDto(Guid? Id, DateOnly Fecha, string Concepto, string? Detalle, string? Titular, decimal Ingreso, decimal Egreso, decimal Saldo,
    decimal Dolares, decimal SaldoDolares);

public sealed record MovimientosFondosDto(decimal SaldoInicial, decimal SaldoInicialDolares, IReadOnlyList<MovimientoFondosDto> Movimientos, decimal Saldo, decimal SaldoDolares);

/// <param name="Tipo">"Ingreso", "Egreso", "Deposito" (de la caja al banco) o "Extraccion" (del banco a la caja).</param>
/// <param name="CuentaId">Vacío: la caja. En depósitos y extracciones es obligatoria.</param>
public sealed record NuevoMovimientoFondosDto(string Tipo, Guid? CuentaId, string? Concepto, decimal Importe, DateOnly? Fecha = null, string Moneda = "Pesos", string? Detalle = null);
