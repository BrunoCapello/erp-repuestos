namespace ErpRepuestos.Contratos.Compras;

/// <summary>Lo que se carga de un proveedor.</summary>
/// <param name="Codigo">Vacío en el alta: toma el siguiente al mayor.</param>
/// <param name="CondicionIva">"ResponsableInscripto", "Monotributo", "ConsumidorFinal" o "Exento".</param>
/// <param name="Contacto">"Atención Sr/Sra" de la orden de compra.</param>
/// <param name="DiasVencimiento">Días para pagarle. Vacío: el plazo general.</param>
/// <param name="Bonificacion">% fijo que se propone en cada renglón.</param>
public sealed record GuardarProveedorDto(
    string? Codigo,
    string RazonSocial,
    string? NombreFantasia,
    string? Cuit,
    string CondicionIva,
    string? IngresosBrutos = null,
    string? Direccion = null,
    string? Localidad = null,
    string? Provincia = null,
    string? CodigoPostal = null,
    string? Telefono = null,
    string? Fax = null,
    string? Contacto = null,
    string? Email = null,
    string? PaginaWeb = null,
    bool CuentaCorriente = true,
    int? DiasVencimiento = null,
    decimal? LimiteCredito = null,
    decimal Bonificacion = 0,
    string? ClaseComprobante = null,
    string? Transporte = null,
    string? Cbu = null,
    string? Observaciones = null);

public sealed record ProveedorDto(Guid Id, string Codigo, bool Activo, DateTimeOffset CreadoEn, GuardarProveedorDto Datos)
{
    public string RazonSocial => Datos.RazonSocial;
}

public sealed record ProveedorResumenDto(
    Guid Id,
    string Codigo,
    string RazonSocial,
    string? Cuit,
    string CondicionIva,
    string? Localidad,
    string? Telefono,
    decimal Bonificacion,
    bool Activo,
    string? NombreFantasia = null);

/// <summary>Filtros del listado. Texto es el código, el CUIT completo o palabras de la razón social o del nombre de fantasía.</summary>
public sealed record FiltroProveedoresDto(string? Texto = null, bool? Inactivos = null, int? Pagina = null, int? Tamano = null);
