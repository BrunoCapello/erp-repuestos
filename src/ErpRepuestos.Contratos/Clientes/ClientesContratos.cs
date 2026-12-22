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
    string? Vendedor = null,
    string? Documento = null,
    string? IngresosBrutos = null,
    string? Zona = null,
    string? Transporte = null,
    DateOnly? UltimaCompra = null);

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
    bool Activo,
    string? Direccion = null,
    string? Zona = null);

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
    string? Vendedor = null,
    string? Documento = null,
    string? IngresosBrutos = null,
    string? Zona = null,
    string? Transporte = null);

/// <summary>Filtros del listado. Texto busca por razón social, nombre de fantasía, CUIT, DNI o código.</summary>
/// <param name="Localidad">Parte del nombre de la localidad. Provincia igual.</param>
/// <param name="Vendedor">Usuario del vendedor.</param>
public sealed record FiltroClientesDto(
    string? Texto = null,
    int? CodigoDesde = null,
    int? CodigoHasta = null,
    string? CondicionIva = null,
    string? Lista = null,
    bool? Inactivos = null,
    int? Pagina = null,
    int? Tamano = null,
    string? Localidad = null,
    string? Provincia = null,
    string? Zona = null,
    string? Vendedor = null);

/// <summary>Las localidades y provincias que ya tienen los clientes, para completar los filtros y la ficha.</summary>
public sealed record LugaresClientesDto(IReadOnlyList<string> Localidades, IReadOnlyList<string> Provincias);
