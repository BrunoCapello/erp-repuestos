namespace ErpRepuestos.Contratos.Clientes;

/// <summary>Condición IVA: "ResponsableInscripto", "Monotributo", "ConsumidorFinal" o "Exento". Lista: "Publico" o "Mayorista".</summary>
public sealed record ClienteDto(
    Guid Id,
    string Codigo,
    string RazonSocial,
    string? NombreFantasia,
    string? Cuit,
    string CondicionIva,
    string? Direccion,
    string? Localidad,
    string? Provincia,
    string? CodigoPostal,
    string? Telefono,
    string? Email,
    string Lista,
    decimal Descuento,
    decimal Recargo,
    bool CuentaCorriente,
    decimal? LimiteCredito,
    string? Observaciones,
    bool Activo,
    DateTimeOffset CreadoEn,
    string? Vendedor = null);

public sealed record ClienteResumenDto(
    Guid Id,
    string Codigo,
    string RazonSocial,
    string? Cuit,
    string CondicionIva,
    string? Localidad,
    string? Telefono,
    string Lista,
    decimal Descuento,
    decimal Recargo,
    bool Activo);

/// <param name="Codigo">Vacío en el alta: toma el siguiente al mayor.</param>
public sealed record GuardarClienteDto(
    string? Codigo,
    string RazonSocial,
    string? NombreFantasia,
    string? Cuit,
    string CondicionIva,
    string? Direccion,
    string? Localidad,
    string? Provincia,
    string? CodigoPostal,
    string? Telefono,
    string? Email,
    string Lista,
    decimal Descuento,
    decimal Recargo,
    bool CuentaCorriente,
    decimal? LimiteCredito,
    string? Observaciones,
    string? Vendedor = null);

/// <summary>Filtros del listado. Texto busca por razón social, nombre de fantasía, CUIT o código.</summary>
public sealed record FiltroClientesDto(
    string? Texto = null,
    int? CodigoDesde = null,
    int? CodigoHasta = null,
    string? CondicionIva = null,
    string? Lista = null,
    bool? Inactivos = null,
    int? Pagina = null,
    int? Tamano = null);
