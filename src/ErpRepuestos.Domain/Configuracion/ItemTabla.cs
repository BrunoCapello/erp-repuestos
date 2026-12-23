using System.Globalization;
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

    /// <summary>No se repite dentro de la tabla. Si no se escribe, se asigna el número que sigue. En las cuentas contables, el número de cuenta.</summary>
    public string? Codigo { get; set; }

    /// <summary>
    /// Los próximos códigos libres de una tabla: siguen al número más alto que ya tiene. Los que no son un número corto
    /// (una cuenta "4.1.01") no cuentan para la numeración.
    /// </summary>
    public static IEnumerable<string> CodigosLibres(IEnumerable<string?> usados)
    {
        const int LargoAutomatico = 9;
        var ultimo = usados.Select(c => c is { Length: <= LargoAutomatico } && int.TryParse(c, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : 0)
            .DefaultIfEmpty(0).Max();
        while (true)
        {
            yield return (++ultimo).ToString(CultureInfo.InvariantCulture);
        }
    }

    public required string Nombre { get; set; }

    /// <summary>La que viene elegida en un comprobante nuevo. Hay una sola por tabla.</summary>
    public bool PorDefecto { get; set; }
}
