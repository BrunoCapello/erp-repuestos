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

/// <summary>
/// Actualización masiva de costos: a los artículos activos que cumplen los filtros se les aplica un porcentaje
/// y el costo nuevo se redondea al múltiplo indicado. Los filtros vacíos no filtran.
/// </summary>
/// <param name="MonedaCosto">"Pesos", "Dolares" o vacío para ambas.</param>
/// <param name="Porcentaje">Ej. 12,5 sube 12,5 %; -10 baja 10 %.</param>
/// <param name="RedondearA">0,01 (centavos), 0,1, 1, 10 o 100.</param>
public sealed record ActualizacionCostosDto(
    Guid? RubroId,
    Guid? FamiliaId,
    Guid? MarcaId,
    string? MonedaCosto,
    decimal Porcentaje,
    decimal RedondearA);

public sealed record CambioCostoDto(Guid Id, int Codigo, string Descripcion, string MonedaCosto, decimal CostoActual, decimal CostoNuevo);

/// <param name="Cantidad">Cuántos artículos cambiarían.</param>
/// <param name="Muestra">Los primeros, por código, para controlar antes de aplicar.</param>
public sealed record VistaPreviaCostosDto(int Cantidad, IReadOnlyList<CambioCostoDto> Muestra);

public sealed record ResultadoActualizacionCostosDto(int Actualizados);
