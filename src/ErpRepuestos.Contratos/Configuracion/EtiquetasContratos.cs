namespace ErpRepuestos.Contratos.Configuracion;

/// <summary>La plancha A4 (medidas en milímetros) y qué lleva cada etiqueta.</summary>
public sealed record FormatoEtiquetasDto(
    int Columnas = 4,
    int Filas = 11,
    decimal Ancho = 47,
    decimal Alto = 20.8m,
    decimal Izquierda = 4.4m,
    decimal Arriba = 9.1m,
    decimal EntreColumnas = 4.4m,
    decimal EntreFilas = 5,
    bool ConLogo = true,
    bool ConPrecio = false,
    bool ConBordes = true);

/// <param name="Empresa">Sale en lugar del logo si no hay uno cargado.</param>
/// <param name="Prefijo">Va pegado adelante del código ("ABC2832"). Las barras no lo llevan: el lector devuelve el código a secas.</param>
public sealed record DatosEtiquetasDto(FormatoEtiquetasDto Formato, string Empresa, byte[]? Logo, string Prefijo = "");
