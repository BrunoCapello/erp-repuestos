using ErpRepuestos.Domain.Comun;

namespace ErpRepuestos.Domain.Articulos;

public enum ListaPrecio
{
    Publico = 1,
    Mayorista = 2,

    /// <summary>Talleres y mecánicos que compran poco: entre la pública y la mayorista.</summary>
    Mecanicos = 3,
}

/// <summary>
/// Un tramo de la tabla de precios: a los artículos cuyo costo en pesos es igual o mayor a <see cref="CostoDesde"/>
/// (y menor al tramo siguiente) se les suma el porcentaje de cada lista. Los tramos los define el usuario.
/// </summary>
public class TramoPrecio : Entidad
{
    public decimal CostoDesde { get; set; }

    /// <summary>Porcentaje que se suma al costo para la lista pública (ej. 300 = +300 %).</summary>
    public decimal MargenPublico { get; set; }

    /// <summary>Porcentaje que se suma al costo para la lista mayorista.</summary>
    public decimal MargenMayorista { get; set; }

    /// <summary>Porcentaje que se suma al costo para la lista de mecánicos.</summary>
    public decimal MargenMecanicos { get; set; }

    public decimal Margen(ListaPrecio lista) => lista switch
    {
        ListaPrecio.Mayorista => MargenMayorista,
        ListaPrecio.Mecanicos => MargenMecanicos,
        _ => MargenPublico,
    };
}

/// <summary>
/// Calcula los precios de venta: costo en pesos (los costos en dólares se pasan con la cotización) más el porcentaje
/// de la lista. El porcentaje sale del margen propio del artículo si lo tiene, o si no del tramo de costo.
/// Un costo menor al primer tramo usa el primer tramo; sin tramos cargados el porcentaje es 0.
/// </summary>
public sealed class TablaPrecios
{
    private readonly List<TramoPrecio> tramos;

    public TablaPrecios(IEnumerable<TramoPrecio> tramos, decimal cotizacionDolar)
    {
        this.tramos = tramos.Where(t => t.Activo).OrderBy(t => t.CostoDesde).ToList();
        CotizacionDolar = cotizacionDolar;
    }

    public decimal CotizacionDolar { get; }

    public IReadOnlyList<TramoPrecio> Tramos => tramos;

    public decimal CostoEnPesos(Articulo a) => a.MonedaCosto == Moneda.Dolares ? a.Costo * CotizacionDolar : a.Costo;

    /// <summary>El tramo que corresponde a un costo en pesos, o null si no hay tramos.</summary>
    public TramoPrecio? TramoPara(decimal costoEnPesos) =>
        tramos.LastOrDefault(t => t.CostoDesde <= costoEnPesos) ?? tramos.FirstOrDefault();

    public decimal Margen(Articulo a, ListaPrecio lista)
    {
        var propio = lista switch
        {
            ListaPrecio.Mayorista => a.MargenMayorista,
            ListaPrecio.Mecanicos => a.MargenMecanicos,
            _ => a.MargenPublico,
        };
        return propio ?? TramoPara(CostoEnPesos(a))?.Margen(lista) ?? 0;
    }

    /// <summary>Precio de venta sin IVA, en pesos, redondeado a centavos.</summary>
    public decimal PrecioNeto(Articulo a, ListaPrecio lista) =>
        Math.Round(CostoEnPesos(a) * (1 + Margen(a, lista) / 100m), 2, MidpointRounding.AwayFromZero);

    /// <summary>Precio de venta con IVA, en pesos.</summary>
    public decimal PrecioFinal(Articulo a, ListaPrecio lista) =>
        Math.Round(PrecioNeto(a, lista) * (1 + a.AlicuotaIva.Porcentaje() / 100m), 2, MidpointRounding.AwayFromZero);
}
