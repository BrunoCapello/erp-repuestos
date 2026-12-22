namespace ErpRepuestos.Domain.Articulos;

/// <summary>La foto de un artículo. Va en su propia tabla para que buscar artículos no traiga las imágenes.</summary>
public class FotoArticulo
{
    /// <summary>El programa la achica antes de mandarla: una de 1200 puntos ronda los 200 KB.</summary>
    public const int TamanoMaximo = 1024 * 1024;

    public Guid ArticuloId { get; set; }

    public required byte[] Datos { get; set; }
}
