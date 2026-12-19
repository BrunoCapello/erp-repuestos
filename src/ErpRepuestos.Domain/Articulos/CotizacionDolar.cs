namespace ErpRepuestos.Domain.Articulos;

/// <summary>
/// Cotización del dólar (comprador) que carga el administrador cuando quiere cambiarla.
/// Se guarda el historial; la vigente es la última. No se modifica ni se borra.
/// </summary>
public class CotizacionDolar
{
    public long Id { get; set; }

    public DateTimeOffset Fecha { get; set; }

    public decimal Valor { get; set; }

    public required string Usuario { get; set; }
}
