namespace ErpRepuestos.Contratos.Articulos;

/// <summary>Fila del listado / resultado de búsqueda.</summary>
public sealed record ArticuloResumenDto(
    Guid Id,
    int Codigo,
    string Descripcion,
    string? Marca,
    string? Rubro,
    string MonedaCosto,
    decimal Costo,
    decimal PrecioNeto,
    decimal PrecioFinal,
    bool Activo);

/// <summary>Ficha completa. Moneda: "Pesos" o "Dolares". Alícuota: "General" (21 %), "Reducida" (10,5 %) o "Exento".</summary>
public sealed record ArticuloDto(
    Guid Id,
    int Codigo,
    string Descripcion,
    Guid? RubroId,
    Guid? FamiliaId,
    Guid? MarcaId,
    string MonedaCosto,
    decimal Costo,
    decimal Margen,
    string AlicuotaIva,
    string? CodigoBarras,
    IReadOnlyList<string> CodigosAlternativos,
    string? Aplicaciones,
    decimal StockMinimo,
    string? Observaciones,
    bool Activo,
    decimal PrecioNeto,
    decimal PrecioFinal,
    decimal? CotizacionDolar);

/// <param name="Codigo">Solo al crear: vacío toma el siguiente número libre. Después no se cambia.</param>
public sealed record GuardarArticuloDto(
    int? Codigo,
    string Descripcion,
    Guid? RubroId,
    Guid? FamiliaId,
    Guid? MarcaId,
    string MonedaCosto,
    decimal Costo,
    decimal Margen,
    string AlicuotaIva,
    string? CodigoBarras,
    IReadOnlyList<string>? CodigosAlternativos,
    string? Aplicaciones,
    decimal StockMinimo,
    string? Observaciones);

/// <summary>Rubro, familia o marca.</summary>
public sealed record ClasificacionDto(Guid Id, string Nombre, bool Activo);

public sealed record GuardarClasificacionDto(string Nombre);

public sealed record CotizacionDto(decimal Valor, DateTimeOffset Fecha, string Usuario);

public sealed record NuevaCotizacionDto(decimal Valor);
