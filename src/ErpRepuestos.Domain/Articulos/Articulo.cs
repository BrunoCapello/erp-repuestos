using ErpRepuestos.Domain.Comun;

namespace ErpRepuestos.Domain.Articulos;

/// <summary>
/// Un artículo (repuesto). Se identifica ante el usuario por <see cref="Codigo"/>, un número visible:
/// los migrados conservan el suyo y los nuevos toman el siguiente al mayor. El <see cref="Entidad.Id"/> es interno.
/// El precio de venta sale de costo + margen; si el costo está en dólares se pasa a pesos con la cotización vigente.
/// </summary>
public class Articulo : Entidad
{
    public int Codigo { get; set; }

    public required string Descripcion { get; set; }

    public Guid? RubroId { get; set; }

    public Rubro? Rubro { get; set; }

    public Guid? FamiliaId { get; set; }

    public Familia? Familia { get; set; }

    public Guid? MarcaId { get; set; }

    public Marca? Marca { get; set; }

    public Moneda MonedaCosto { get; set; } = Moneda.Pesos;

    /// <summary>Costo sin IVA, en <see cref="MonedaCosto"/>.</summary>
    public decimal Costo { get; set; }

    /// <summary>Margen sobre el costo, en porcentaje (ej. 45 = 45 %).</summary>
    public decimal Margen { get; set; }

    public AlicuotaIva AlicuotaIva { get; set; } = AlicuotaIva.General;

    public string? CodigoBarras { get; set; }

    /// <summary>Otros códigos con los que se busca el artículo (de fábrica, de proveedor, de origen).</summary>
    public List<string> CodigosAlternativos { get; set; } = [];

    /// <summary>Motos o modelos en los que va el repuesto. Texto libre, se usa en la búsqueda.</summary>
    public string? Aplicaciones { get; set; }

    public decimal StockMinimo { get; set; }

    public string? Observaciones { get; set; }

    /// <summary>Precio de venta sin IVA, en pesos, redondeado a centavos.</summary>
    public decimal PrecioNeto(decimal cotizacionDolar)
    {
        var enMonedaCosto = Costo * (1 + Margen / 100m);
        var enPesos = MonedaCosto == Moneda.Dolares ? enMonedaCosto * cotizacionDolar : enMonedaCosto;
        return Math.Round(enPesos, 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>Precio de venta con IVA, en pesos.</summary>
    public decimal PrecioFinal(decimal cotizacionDolar) =>
        Math.Round(PrecioNeto(cotizacionDolar) * (1 + AlicuotaIva.Porcentaje() / 100m), 2, MidpointRounding.AwayFromZero);
}

public enum Moneda
{
    Pesos = 1,
    Dolares = 2,
}

/// <summary>Alícuotas de IVA que se usan en repuestos. La equivalencia con los códigos de ARCA se resuelve en la fase fiscal.</summary>
public enum AlicuotaIva
{
    General = 1,
    Reducida = 2,
    Exento = 3,
}

public static class AlicuotaIvaExtensiones
{
    public static decimal Porcentaje(this AlicuotaIva alicuota) => alicuota switch
    {
        AlicuotaIva.General => 21m,
        AlicuotaIva.Reducida => 10.5m,
        _ => 0m,
    };
}
