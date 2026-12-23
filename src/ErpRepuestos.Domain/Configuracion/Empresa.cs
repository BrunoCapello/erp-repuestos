using ErpRepuestos.Domain.Clientes;
using ErpRepuestos.Domain.Comun;

namespace ErpRepuestos.Domain.Configuracion;

/// <summary>Los datos propios que salen impresos en los comprobantes. Hay una sola.</summary>
public class Empresa : Entidad
{
    /// <summary>Tope del logo: alcanza para una buena imagen y no hace pesada cada impresión.</summary>
    public const int TamanoMaximoLogo = 512 * 1024;

    /// <summary>Nombre comercial, el que va en grande si no hay logo.</summary>
    public string Nombre { get; set; } = "";

    /// <summary>Razón social o titular ("de Fulano de Tal").</summary>
    public string? RazonSocial { get; set; }

    public string? Cuit { get; set; }

    public CondicionIva CondicionIva { get; set; } = CondicionIva.ResponsableInscripto;

    public string? IngresosBrutos { get; set; }

    public DateOnly? InicioActividades { get; set; }

    public string? Direccion { get; set; }

    public string? Localidad { get; set; }

    public string? Provincia { get; set; }

    public string? CodigoPostal { get; set; }

    public string? Telefono { get; set; }

    public string? Email { get; set; }

    /// <summary>Se antepone al código de cada artículo en facturas, remitos y etiquetas (ej. "ABC" + "2832" = "ABC2832"). En la nota de pedido no.</summary>
    public string? PrefijoCodigo { get; set; }

    /// <summary>Texto libre al pie de todos los comprobantes.</summary>
    public string? Pie { get; set; }

    /// <summary>PNG o JPG.</summary>
    public byte[]? Logo { get; set; }
}
