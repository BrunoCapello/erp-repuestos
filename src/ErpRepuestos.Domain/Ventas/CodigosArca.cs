using ErpRepuestos.Domain.Clientes;

namespace ErpRepuestos.Domain.Ventas;

/// <summary>Las tablas de ARCA: las usan el pedido de CAE y el QR de la factura impresa.</summary>
public static class CodigosArca
{
    private const int Cuit = 80;
    private const int Dni = 96;
    private const int SinIdentificar = 99;

    /// <summary>Tipo de comprobante.</summary>
    public static int Tipo(TipoComprobante tipo, string letra) => (tipo, letra) switch
    {
        (TipoComprobante.Factura, "A") => 1,
        (TipoComprobante.NotaDebito, "A") => 2,
        (TipoComprobante.NotaCredito, "A") => 3,
        (TipoComprobante.Factura, "B") => 6,
        (TipoComprobante.NotaDebito, "B") => 7,
        (TipoComprobante.NotaCredito, "B") => 8,
        _ => throw new ArgumentOutOfRangeException(nameof(tipo), $"{tipo} {letra} no va a ARCA."),
    };

    /// <summary>Condición frente al IVA de quien recibe.</summary>
    public static int Condicion(CondicionIva condicion) => condicion switch
    {
        CondicionIva.ResponsableInscripto => 1,
        CondicionIva.Exento => 4,
        CondicionIva.Monotributo => 6,
        _ => 5,
    };

    /// <summary>Tipo y número de documento: el CUIT; si no tiene, el DNI; si tampoco, sin identificar.</summary>
    public static (int Tipo, long Numero) Documento(string? cuit, string? documento)
    {
        if (cuit is { Length: 11 } && long.TryParse(cuit, out var n))
        {
            return (Cuit, n);
        }

        return long.TryParse(new string((documento ?? "").Where(char.IsAsciiDigit).ToArray()), out var dni) && dni is >= 1_000_000 and <= 99_999_999
            ? (Dni, dni)
            : (SinIdentificar, 0);
    }
}
