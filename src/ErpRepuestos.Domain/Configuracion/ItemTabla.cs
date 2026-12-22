using ErpRepuestos.Domain.Comun;

namespace ErpRepuestos.Domain.Configuracion;

/// <summary>Las listas cortas que se eligen en los comprobantes y se administran todas en "Tablas auxiliares".</summary>
public enum TipoTabla
{
    /// <summary>Clase del comprobante (ej. Bienes de cambio, Servicios).</summary>
    ClaseComprobante = 1,

    /// <summary>Cuenta contable a la que va la venta (ej. Ventas) y las "Otras cuentas".</summary>
    CuentaContable = 2,

    /// <summary>Quién lleva la mercadería.</summary>
    Transporte = 3,

    /// <summary>Datos propios del comercio que se agregan al comprobante (ej. "Patente", "Orden de trabajo").</summary>
    CampoDinamico = 4,

    /// <summary>Bancos que se ofrecen al cargar un cheque.</summary>
    Banco = 5,

    /// <summary>Zona de reparto o de venta de los clientes.</summary>
    Zona = 6,
}

/// <summary>
/// Una opción de una tabla auxiliar. El comprobante guarda el nombre (no el Id), así queda igual aunque después
/// la opción se renombre o se dé de baja.
/// </summary>
public class ItemTabla : Entidad
{
    public const int LargoNombre = 100;

    public TipoTabla Tipo { get; set; }

    /// <summary>Opcional. En las cuentas contables, el número de cuenta.</summary>
    public string? Codigo { get; set; }

    public required string Nombre { get; set; }

    /// <summary>La que viene elegida en un comprobante nuevo. Hay una sola por tabla.</summary>
    public bool PorDefecto { get; set; }
}
