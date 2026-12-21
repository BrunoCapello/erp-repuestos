using ErpRepuestos.Domain.Comun;

namespace ErpRepuestos.Domain.Articulos;

/// <summary>
/// Un artículo (repuesto). Se identifica ante el usuario por <see cref="Codigo"/>, un número visible que se guarda
/// como texto para respetar los ceros adelante: "09940" y "9940" son artículos distintos (así vienen de Flexxus).
/// Los migrados conservan el suyo y los nuevos toman el siguiente al mayor. El <see cref="Entidad.Id"/> es interno.
/// El precio de venta no se guarda: lo calcula <see cref="TablaPrecios"/> a partir del costo y del porcentaje de cada lista.
/// </summary>
public class Articulo : Entidad
{
    private string codigo = "";

    /// <summary>Solo dígitos. Al asignarlo se recalcula <see cref="CodigoNumero"/>.</summary>
    public string Codigo
    {
        get => codigo;
        set
        {
            codigo = value;
            CodigoNumero = Numero(value);
        }
    }

    /// <summary>Valor numérico del código, para ordenar, filtrar por rango y calcular el próximo. No es único.</summary>
    public long CodigoNumero { get; private set; }

    /// <summary>Ubicación física en el depósito (estante o casillero, p. ej. "10D"). Sale en la nota de pedido.</summary>
    public string? Ubicacion { get; set; }

    public const int LargoMaximoCodigo = 15;

    public const int LargoMaximoUbicacion = 20;

    public static bool CodigoValido(string? valor) =>
        !string.IsNullOrEmpty(valor) && valor.Length <= LargoMaximoCodigo && valor.All(char.IsAsciiDigit);

    private static long Numero(string valor) =>
        CodigoValido(valor) && long.TryParse(valor, out var n) ? n : 0;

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

    /// <summary>Porcentaje propio para la lista pública (ej. 45 = 45 %). Vacío: se usa el del tramo de costo.</summary>
    public decimal? MargenPublico { get; set; }

    /// <summary>Porcentaje propio para la lista mayorista. Vacío: se usa el del tramo de costo.</summary>
    public decimal? MargenMayorista { get; set; }

    public AlicuotaIva AlicuotaIva { get; set; } = AlicuotaIva.General;

    public string? CodigoBarras { get; set; }

    /// <summary>Otros códigos con los que se busca el artículo (de fábrica, de proveedor, de origen).</summary>
    public List<string> CodigosAlternativos { get; set; } = [];

    /// <summary>Motos o modelos en los que va el repuesto. Texto libre, se usa en la búsqueda.</summary>
    public string? Aplicaciones { get; set; }

    public decimal StockMinimo { get; set; }

    public string? Observaciones { get; set; }

    /// <summary>Si se puede vender aunque el stock quede negativo. Por defecto sí, como estaba en el sistema anterior.</summary>
    public bool PermiteStockNegativo { get; set; } = true;

    /// <summary>Cuándo se cambió el costo por última vez (a mano o por actualización masiva).</summary>
    public DateTimeOffset? CostoModificadoEn { get; set; }

    /// <summary>Si el artículo se publica en la web de clientes.</summary>
    public bool PublicarWeb { get; set; }

    /// <summary>Si aparece entre los destacados de la web.</summary>
    public bool DestacadoWeb { get; set; }

    /// <summary>Texto largo para la web. Vacío: se usa la descripción.</summary>
    public string? DescripcionWeb { get; set; }

    /// <summary>Anota que el costo cambió ahora. Se recorta a microsegundos, la precisión con la que lo guarda la base.</summary>
    public void MarcarCambioDeCosto(DateTimeOffset ahora) =>
        CostoModificadoEn = new DateTimeOffset(ahora.UtcTicks - ahora.UtcTicks % 10, TimeSpan.Zero);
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
