using ErpRepuestos.Contratos.Configuracion;

namespace ErpRepuestos.Contratos.Tesoreria;

/// <param name="Codigo">3 cifras.</param>
public sealed record SucursalBancoDto(Guid Id, Guid BancoId, string Codigo, string Nombre, string? Direccion, string? Telefono, bool Activa);

public sealed record GuardarSucursalBancoDto(string Codigo, string Nombre, string? Direccion = null, string? Telefono = null, bool Activa = true);

/// <summary>Alta rápida desde la carga de un cheque. Si el banco ya está, se usa ese y solo se agrega la sucursal.</summary>
public sealed record AgregarBancoDto(string? CodigoBanco, string? Banco, string? CodigoSucursal = null, string? Sucursal = null);

public sealed record BancoAgregadoDto(ItemTablaDto Banco, SucursalBancoDto? Sucursal);

/// <summary>Un comprobante que se pagó con el cheque.</summary>
public sealed record ImputadoChequeDto(DateOnly Fecha, string Tipo, string Numero, decimal Total, decimal Pagado);

/// <summary>Todo lo que pasó con un cheque: de dónde vino, qué pagó y a dónde fue.</summary>
/// <param name="FechaOrigen">La del recibo o la factura con que entró.</param>
/// <param name="Destinatario">La cuenta o el proveedor. Vacío si sigue en cartera.</param>
/// <param name="ComprobanteSalida">El pago con el que se entregó.</param>
public sealed record SeguimientoChequeDto(
    ChequeDto Cheque,
    DateOnly? FechaOrigen,
    IReadOnlyList<ImputadoChequeDto> Imputados,
    string? Destinatario,
    string? ComprobanteSalida,
    DateOnly? FechaSalida);
