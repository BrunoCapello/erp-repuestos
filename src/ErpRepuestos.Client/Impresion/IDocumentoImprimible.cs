namespace ErpRepuestos.Client.Impresion;

/// <summary>Lo que se puede ver en la vista preliminar y mandar a la impresora, en hojas A4.</summary>
public interface IDocumentoImprimible
{
    /// <summary>Encabezado de la ventana (ej. "FACTURA 0001-00000012").</summary>
    string Nombre { get; }

    /// <summary>Nombre sugerido para el archivo, sin extensión.</summary>
    string NombreArchivo { get; }

    int CantidadHojas { get; }

    byte[] Pdf();

    /// <summary>Cada hoja como PNG.</summary>
    /// <param name="ppp">Puntos por pulgada: 110 alcanza para la pantalla; para la impresora, 300.</param>
    /// <param name="maximo">Hasta cuántas hojas dibujar, desde la primera.</param>
    IReadOnlyList<byte[]> Imagenes(int ppp, int maximo = int.MaxValue);
}
