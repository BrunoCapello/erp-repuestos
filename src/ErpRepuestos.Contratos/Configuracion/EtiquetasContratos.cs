namespace ErpRepuestos.Contratos.Configuracion;

/// <summary>La plancha A4 (medidas en milímetros) y qué lleva cada etiqueta.</summary>
public sealed record FormatoEtiquetasDto(
    int Columnas = 3,
    int Filas = 8,
    decimal Ancho = 70,
    decimal Alto = 37,
    decimal Izquierda = 0,
    decimal Arriba = 0.5m,
    decimal EntreColumnas = 0,
    decimal EntreFilas = 0,
    bool ConLogo = true,
    bool ConPrecio = false,
    bool ConBordes = false);

/// <param name="Empresa">Sale en lugar del logo si no hay uno cargado.</param>
public sealed record DatosEtiquetasDto(FormatoEtiquetasDto Formato, string Empresa, byte[]? Logo);
