namespace ErpRepuestos.Contratos.Clientes;

/// <summary>Un descuento del cliente. Tipo: "Rubro", "Marca" o "Articulo".</summary>
/// <param name="Id">El rubro, la marca o el artículo.</param>
/// <param name="Codigo">Solo los artículos tienen. Al guardar no hace falta mandar el código ni la descripción.</param>
public sealed record DescuentoClienteDto(string Tipo, Guid Id, decimal Porcentaje, string? Codigo = null, string? Descripcion = null);

/// <summary>Qué puede hacer el cliente en la web.</summary>
public sealed record PermisosWebDto(
    bool NotasPedido = false,
    bool SaldoCuenta = false,
    bool MovimientosCuenta = false,
    bool Precios = false,
    bool Stock = false,
    bool Adicionales = false);

/// <summary>Condición IVA: "ResponsableInscripto", "Monotributo", "ConsumidorFinal" o "Exento". Lista: "Publico" o "Mayorista".</summary>
/// <param name="CuentaBloqueada">Por qué hoy se le factura solo de contado aunque tenga cuenta corriente. Vacío: puede usarla.</param>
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
    DateOnly? UltimaCompra = null,
    string? Barrio = null,
    string? Celular = null,
    DateOnly? FechaNacimiento = null,
    bool Facturable = true,
    string CondicionHabitual = "CuentaCorriente",
    bool CuentaDeshabilitada = false,
    int? DiasVencidosMaximo = null,
    bool ListaFija = false,
    bool VendedorFijo = false,
    bool TransporteFijo = false,
    int? PrioridadPedido = null,
    PermisosWebDto? PermisosWeb = null,
    IReadOnlyList<DescuentoClienteDto>? Descuentos = null,
    string? UsuarioAlta = null,
    DateOnly? FechaAlta = null,
    string? CuentaBloqueada = null);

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

/// <param name="CondicionHabitual">"Contado" o "CuentaCorriente".</param>
/// <param name="Descuentos">La lista completa. Null: quedan como estaban.</param>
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
    string? Transporte = null,
    string? Barrio = null,
    string? Celular = null,
    DateOnly? FechaNacimiento = null,
    bool Facturable = true,
    string CondicionHabitual = "CuentaCorriente",
    bool CuentaDeshabilitada = false,
    int? DiasVencidosMaximo = null,
    bool ListaFija = false,
    bool VendedorFijo = false,
    bool TransporteFijo = false,
    int? PrioridadPedido = null,
    PermisosWebDto? PermisosWeb = null,
    IReadOnlyList<DescuentoClienteDto>? Descuentos = null);

/// <summary>Filtros del listado. Texto busca por razón social, nombre de fantasía, CUIT, DNI o código.</summary>
/// <param name="Localidad">Parte del nombre de la localidad. Provincia igual.</param>
/// <param name="Vendedor">Usuario del vendedor.</param>
/// <param name="RazonSocial">Palabras de la razón social, en cualquier orden. El nombre de fantasía igual.</param>
/// <param name="Cuit">Parte del CUIT, con o sin guiones. El documento igual, con o sin puntos.</param>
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
    string? Vendedor = null,
    string? RazonSocial = null,
    string? NombreFantasia = null,
    string? Cuit = null,
    string? Documento = null,
    string? Email = null);

/// <summary>Las localidades y provincias que ya tienen los clientes, para completar los filtros y la ficha.</summary>
public sealed record LugaresClientesDto(IReadOnlyList<string> Localidades, IReadOnlyList<string> Provincias);
