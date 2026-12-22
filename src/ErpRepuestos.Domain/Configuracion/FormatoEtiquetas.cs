using ErpRepuestos.Domain.Comun;

namespace ErpRepuestos.Domain.Configuracion;

/// <summary>Cómo es la plancha A4 de etiquetas que se usa y qué lleva cada una. Hay un solo formato. Medidas en milímetros.</summary>
public class FormatoEtiquetas : Entidad
{
    public int Columnas { get; set; } = 3;

    public int Filas { get; set; } = 8;

    public decimal Ancho { get; set; } = 70;

    public decimal Alto { get; set; } = 37;

    /// <summary>Del borde izquierdo de la hoja a la primera etiqueta.</summary>
    public decimal Izquierda { get; set; }

    /// <summary>Del borde de arriba de la hoja a la primera etiqueta.</summary>
    public decimal Arriba { get; set; } = 0.5m;

    /// <summary>Espacio entre una columna y la siguiente.</summary>
    public decimal EntreColumnas { get; set; }

    /// <summary>Espacio entre una fila y la siguiente.</summary>
    public decimal EntreFilas { get; set; }

    public bool ConLogo { get; set; } = true;

    /// <summary>Precio de la lista público, con IVA.</summary>
    public bool ConPrecio { get; set; }

    /// <summary>Dibuja el borde de cada etiqueta: para recortar en hoja común o para ver si la plancha está bien medida.</summary>
    public bool ConBordes { get; set; }
}
