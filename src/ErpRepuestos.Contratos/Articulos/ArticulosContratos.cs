namespace ErpRepuestos.Contratos.Articulos;

/// <summary>Fila del listado / resultado de búsqueda.</summary>
/// <param name="Proveedor">El del último ingreso.</param>
/// <param name="CodigoProveedor">El código que ese proveedor le da al artículo.</param>
/// <param name="Costo">Vacío: quien consulta no puede ver los costos.</param>
public sealed record ArticuloResumenDto(
    Guid Id,
    string Codigo,
    string Descripcion,
    string? Marca,
    string? Rubro,
    string MonedaCosto,
    decimal? Costo,
    PreciosDto Precios,
    bool Activo,
    bool PublicarWeb = false,
    bool PermiteStockNegativo = true,
    string? Familia = null,
    string? Proveedor = null,
    string? CodigoProveedor = null)
{
    public ArticuloResumenDto SinCostos() => this with { Costo = null, Precios = Precios.SinCostos() };
}

/// <summary>Un proveedor del artículo.</summary>
/// <param name="Codigo">El código del proveedor en el sistema.</param>
/// <param name="CodigoArticulo">Cómo llama el proveedor a este artículo.</param>
/// <param name="UltimoIngreso">La última vez que entró mercadería de este proveedor. Vacío: nunca.</param>
/// <param name="Precio">El de su lista, sin IVA.</param>
public sealed record ArticuloProveedorDto(Guid ProveedorId, string Codigo, string RazonSocial, string? CodigoArticulo, DateOnly? UltimoIngreso,
    decimal? Precio = null, string MonedaPrecio = "Pesos", DateOnly? VigenciaPrecio = null);

public sealed record GuardarArticuloProveedorDto(Guid ProveedorId, string? CodigoArticulo, decimal? Precio = null, string MonedaPrecio = "Pesos");

/// <summary>Un proveedor para elegir en la ficha o filtrar el listado.</summary>
public sealed record OpcionProveedorDto(Guid Id, string Codigo, string RazonSocial);

/// <summary>
/// Precios de venta en pesos de las dos listas, sin y con IVA, y el porcentaje que se aplicó a cada una
/// (el propio del artículo o el del tramo de costo). El porcentaje va vacío si quien consulta no puede ver los costos.
/// </summary>
public sealed record PreciosDto(
    decimal? MargenPublico,
    decimal PublicoNeto,
    decimal PublicoFinal,
    decimal? MargenMayorista,
    decimal MayoristaNeto,
    decimal MayoristaFinal,
    decimal? MargenMecanicos = 0,
    decimal MecanicosNeto = 0,
    decimal MecanicosFinal = 0)
{
    /// <summary>Con el porcentaje y el precio se saca el costo: tampoco va.</summary>
    public PreciosDto SinCostos() => this with { MargenPublico = null, MargenMayorista = null, MargenMecanicos = null };
}

/// <summary>Ficha completa. Moneda: "Pesos" o "Dolares". Alícuota: "General" (21 %), "Reducida" (10,5 %) o "Exento".</summary>
public sealed record ArticuloDto(
    Guid Id,
    string Codigo,
    string Descripcion,
    Guid? RubroId,
    Guid? FamiliaId,
    Guid? MarcaId,
    string MonedaCosto,
    decimal? Costo,
    decimal? MargenPublico,
    decimal? MargenMayorista,
    string AlicuotaIva,
    string? CodigoBarras,
    IReadOnlyList<string> CodigosAlternativos,
    string? Aplicaciones,
    decimal StockMinimo,
    string? Observaciones,
    bool Activo,
    PreciosDto Precios,
    decimal? CotizacionDolar,
    DateTimeOffset CreadoEn = default,
    DateTimeOffset? CostoModificadoEn = null,
    bool PermiteStockNegativo = true,
    bool PublicarWeb = false,
    bool DestacadoWeb = false,
    string? DescripcionWeb = null,
    string? Ubicacion = null,
    decimal? MargenMecanicos = null,
    decimal? DescuentoMaximoPublico = null,
    decimal? DescuentoMaximoMayorista = null,
    decimal? DescuentoMaximoMecanicos = null,
    decimal? CostoPromedio = null,
    decimal ImpuestoInterno = 0,
    int? GarantiaMeses = null,
    decimal StockOptimo = 0,
    decimal StockMaximo = 0,
    string? PosicionArancelaria = null,
    IReadOnlyList<ArticuloProveedorDto>? Proveedores = null,
    bool TieneFoto = false)
{
    /// <summary>La ficha para quien no puede ver los costos: sin costo, porcentajes ni precios de compra.</summary>
    public ArticuloDto SinCostos() => this with
    {
        Costo = null,
        CostoPromedio = null,
        CostoModificadoEn = null,
        MargenPublico = null,
        MargenMayorista = null,
        MargenMecanicos = null,
        Precios = Precios.SinCostos(),
        Proveedores = Proveedores?.Select(p => p with { Precio = null, VigenciaPrecio = null }).ToList(),
    };
}

/// <summary>Una imagen PNG o JPG. Al guardar, vacía saca la que había.</summary>
public sealed record FotoArticuloDto(byte[]? Datos);

/// <param name="Codigo">Solo al crear: vacío toma el siguiente número libre. Solo dígitos; los ceros adelante se respetan. Después no se cambia.</param>
/// <param name="MargenPublico">Porcentaje propio para la lista pública; vacío usa el tramo de costo.</param>
/// <param name="MargenMayorista">Porcentaje propio para la lista mayorista; vacío usa el tramo de costo.</param>
/// <param name="DescripcionWeb">Texto largo para la web; vacío usa la descripción.</param>
/// <param name="Proveedores">La lista completa: los que no vienen se quitan. null no toca los que tiene.</param>
public sealed record GuardarArticuloDto(
    string? Codigo,
    string Descripcion,
    Guid? RubroId,
    Guid? FamiliaId,
    Guid? MarcaId,
    string MonedaCosto,
    decimal Costo,
    decimal? MargenPublico,
    decimal? MargenMayorista,
    string AlicuotaIva,
    string? CodigoBarras,
    IReadOnlyList<string>? CodigosAlternativos,
    string? Aplicaciones,
    decimal StockMinimo,
    string? Observaciones,
    bool PermiteStockNegativo = true,
    bool PublicarWeb = false,
    bool DestacadoWeb = false,
    string? DescripcionWeb = null,
    string? Ubicacion = null,
    decimal? MargenMecanicos = null,
    decimal? DescuentoMaximoPublico = null,
    decimal? DescuentoMaximoMayorista = null,
    decimal? DescuentoMaximoMecanicos = null,
    decimal ImpuestoInterno = 0,
    int? GarantiaMeses = null,
    decimal StockOptimo = 0,
    decimal StockMaximo = 0,
    string? PosicionArancelaria = null,
    IReadOnlyList<GuardarArticuloProveedorDto>? Proveedores = null);

/// <summary>
/// Filtros del listado de artículos. Los vacíos no filtran. Las fechas de alta van con hora local:
/// <paramref name="AltaHasta"/> no se incluye (para "hasta el 15" se manda el 16 a las 0 h).
/// </summary>
/// <param name="Texto">Código propio, código de origen (el del proveedor) o palabras de la descripción, en cualquier orden.</param>
/// <param name="Inactivos">Incluir los dados de baja.</param>
/// <param name="SoloInactivos">Solo los dados de baja.</param>
/// <param name="SoloWeb">Solo los publicados en la web.</param>
/// <param name="CodigoBarras">Código de barras que empieza con este texto.</param>
/// <param name="Proveedor">Solo los que trae ese proveedor.</param>
public sealed record FiltroArticulosDto(
    string? Texto = null,
    Guid? Rubro = null,
    Guid? Familia = null,
    Guid? Marca = null,
    bool? Inactivos = null,
    int? CodigoDesde = null,
    int? CodigoHasta = null,
    DateTimeOffset? AltaDesde = null,
    DateTimeOffset? AltaHasta = null,
    bool? SoloWeb = null,
    int? Pagina = null,
    int? Tamano = null,
    string? CodigoBarras = null,
    bool? SoloDestacados = null,
    bool? SoloInactivos = null,
    Guid? Proveedor = null);

/// <summary>Los artículos que coinciden con lo escrito, para elegir uno.</summary>
/// <param name="PorCodigo">Lo escrito es exactamente un código (propio, de origen, de barras o alternativo). Si no, se encontró por la descripción.</param>
public sealed record BusquedaArticulosDto<T>(bool PorCodigo, IReadOnlyList<T> Articulos);

/// <summary>Rubro, familia o marca.</summary>
public sealed record ClasificacionDto(Guid Id, string Nombre, bool Activo);

/// <summary>Un artículo que no se trabaja: no sale en ninguna búsqueda, lista de precios ni pedido.</summary>
/// <param name="Pedido">Lo que falta facturar en notas de pedido.</param>
public sealed record ArticuloInactivoDto(Guid Id, string Codigo, string Descripcion, string? Marca, string? Rubro, string? Proveedor, decimal Stock, decimal Pedido = 0);

/// <summary>Pasa varios artículos a inactivos, o los reactiva.</summary>
/// <param name="Codigos">Tal cual, con los ceros de adelante.</param>
/// <param name="Simular">Devuelve cuáles cambiarían, sin cambiar nada.</param>
public sealed record CambiarActivosDto(IReadOnlyList<string> Codigos, bool Activo, bool Simular = false);

/// <param name="Articulos">Los que cambian (o cambiarían).</param>
/// <param name="YaEstaban">Códigos que ya estaban así.</param>
/// <param name="NoEncontrados">Códigos que no son de ningún artículo.</param>
public sealed record CambioActivosDto(IReadOnlyList<ArticuloInactivoDto> Articulos, IReadOnlyList<string> YaEstaban, IReadOnlyList<string> NoEncontrados);

public sealed record MarcaDeArticuloDto(string Codigo, string Marca);

/// <summary>Pone la marca a varios artículos por código. Las marcas que no existen se crean.</summary>
/// <param name="Simular">Devuelve qué cambiaría, sin cambiar nada.</param>
public sealed record CargarMarcasDto(IReadOnlyList<MarcaDeArticuloDto> Articulos, bool Simular = false);

/// <param name="MarcaActual">Vacía: no tiene, o es la que el sistema anterior usaba para los que no tenían.</param>
public sealed record CambioMarcaDto(string Codigo, string Descripcion, string? MarcaActual, string MarcaNueva);

/// <param name="Cambios">Los que cambian (o cambiarían).</param>
/// <param name="YaEstaban">Cuántos ya tenían esa marca.</param>
/// <param name="NoEncontrados">Códigos que no son de ningún artículo.</param>
/// <param name="MarcasNuevas">Las que se crean porque no existían.</param>
public sealed record CargaMarcasDto(
    IReadOnlyList<CambioMarcaDto> Cambios, int YaEstaban, IReadOnlyList<string> NoEncontrados, IReadOnlyList<string> MarcasNuevas);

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
/// <param name="ProveedorId">Los artículos que tienen cargado a ese proveedor, sea o no el único.</param>
public sealed record ActualizacionCostosDto(
    Guid? RubroId,
    Guid? FamiliaId,
    Guid? MarcaId,
    string? MonedaCosto,
    decimal Porcentaje,
    decimal RedondearA,
    Guid? ProveedorId = null);

public sealed record CambioCostoDto(Guid Id, string Codigo, string Descripcion, string MonedaCosto, decimal CostoActual, decimal CostoNuevo);

/// <param name="Cantidad">Cuántos artículos cambiarían.</param>
/// <param name="Muestra">Los primeros, por código, para controlar antes de aplicar.</param>
public sealed record VistaPreviaCostosDto(int Cantidad, IReadOnlyList<CambioCostoDto> Muestra);

public sealed record ResultadoActualizacionCostosDto(int Actualizados);

/// <summary>Un tramo de la tabla de precios: desde qué costo en pesos rige y cuánto se suma en cada lista.</summary>
public sealed record TramoPrecioDto(Guid Id, decimal CostoDesde, decimal MargenPublico, decimal MargenMayorista, decimal MargenMecanicos = 0);

/// <param name="Id">Vacío para un tramo nuevo.</param>
public sealed record TramoPrecioEditadoDto(Guid? Id, decimal CostoDesde, decimal MargenPublico, decimal MargenMayorista, decimal MargenMecanicos = 0);

/// <summary>La tabla completa: los tramos que no vienen se dan de baja.</summary>
public sealed record GuardarTramosDto(IReadOnlyList<TramoPrecioEditadoDto> Tramos);
