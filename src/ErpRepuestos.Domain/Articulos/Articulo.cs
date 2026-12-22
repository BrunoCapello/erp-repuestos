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
            CodigoNumero = CodigoVisible.Numero(value);
        }
    }

    /// <summary>Valor numérico del código, para ordenar, filtrar por rango y calcular el próximo. No es único.</summary>
    public long CodigoNumero { get; private set; }

    /// <summary>Ubicación física en el depósito (estante o casillero, p. ej. "10D"). Sale en la nota de pedido.</summary>
    public string? Ubicacion { get; set; }

    public const int LargoMaximoCodigo = CodigoVisible.LargoMaximo;

    public const int LargoMaximoUbicacion = 20;

    public const int LargoMaximoPosicionArancelaria = 20;

    public static bool CodigoValido(string? valor) => CodigoVisible.Valido(valor);

    /// <summary>El tope de descuento de la lista indicada; null = sin tope.</summary>
    public decimal? DescuentoMaximo(ListaPrecio lista) => lista switch
    {
        ListaPrecio.Mayorista => DescuentoMaximoMayorista,
        ListaPrecio.Mecanicos => DescuentoMaximoMecanicos,
        _ => DescuentoMaximoPublico,
    };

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

    /// <summary>Porcentaje propio para la lista de mecánicos; null = usa el tramo de costo.</summary>
    public decimal? MargenMecanicos { get; set; }

    /// <summary>Descuento máximo que se puede hacer sobre el precio de la lista pública (%). Vacío: sin tope.</summary>
    public decimal? DescuentoMaximoPublico { get; set; }

    /// <summary>Descuento máximo sobre el precio de la lista mayorista (%). Vacío: sin tope.</summary>
    public decimal? DescuentoMaximoMayorista { get; set; }

    /// <summary>Descuento máximo sobre el precio de la lista de mecánicos (%). Vacío: sin tope.</summary>
    public decimal? DescuentoMaximoMecanicos { get; set; }

    /// <summary>
    /// Costo promedio ponderado (PPP), en pesos y sin IVA. No se carga a mano: lo recalcula cada compra
    /// (Fase 4) con (stock × PPP anterior + cantidad comprada × costo de compra) / stock nuevo. Vacío: todavía no hubo compras.
    /// </summary>
    public decimal? CostoPromedio { get; set; }

    public AlicuotaIva AlicuotaIva { get; set; } = AlicuotaIva.General;

    /// <summary>Impuestos internos (%), sobre el importe sin IVA. Casi siempre 0.</summary>
    public decimal ImpuestoInterno { get; set; }

    /// <summary>Garantía que se da al venderlo, en meses. Vacío: sin garantía.</summary>
    public int? GarantiaMeses { get; set; }

    /// <summary>Posición arancelaria (NCM), para importarlo. Ej. "8714.10.00".</summary>
    public string? PosicionArancelaria { get; set; }

    /// <summary>Cuándo se cargó la foto, que está aparte (<see cref="FotoArticulo"/>). Vacío: no tiene.</summary>
    public DateTimeOffset? FotoCargadaEn { get; set; }

    /// <summary>Quiénes lo traen y con qué código.</summary>
    public List<ArticuloProveedor> Proveedores { get; set; } = [];

    public string? CodigoBarras { get; set; }

    /// <summary>Otros códigos con los que se busca el artículo (de fábrica, de proveedor, de origen).</summary>
    public List<string> CodigosAlternativos { get; set; } = [];

    /// <summary>Motos o modelos en los que va el repuesto. Texto libre, se usa en la búsqueda.</summary>
    public string? Aplicaciones { get; set; }

    public decimal StockMinimo { get; set; }

    /// <summary>Hasta cuánto conviene reponer cuando baja del mínimo. 0: solo hasta el mínimo.</summary>
    public decimal StockOptimo { get; set; }

    /// <summary>Lo más que conviene tener guardado. 0: sin tope. Es un aviso, no impide comprar.</summary>
    public decimal StockMaximo { get; set; }

    /// <summary>Lo que falta pedir para una cantidad disponible: si no llega al mínimo, se repone hasta el óptimo.</summary>
    public decimal Reponer(decimal disponible) =>
        disponible >= StockMinimo ? 0 : Math.Max(StockOptimo, StockMinimo) - disponible;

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
