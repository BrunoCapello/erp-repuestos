using System.Globalization;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Lo que se puede copiar de un renglón de comprobante.</summary>
/// <param name="Proveedor">null si esa grilla no lo tiene.</param>
public sealed record DatosFila(string Codigo, string Descripcion, string? Proveedor, decimal? Cantidad, decimal? Bonificacion, decimal? Precio, decimal Total);

/// <summary>Un renglón que se puede seleccionar, copiar y borrar en la grilla.</summary>
public interface IFilaCopiable
{
    /// <summary>false en el renglón vacío del final.</summary>
    bool Cargado { get; }

    DatosFila Datos { get; }
}

public enum CampoFila
{
    Codigo,
    Descripcion,
    Proveedor,
    Cantidad,
    Precio,
    Todo,
}

/// <summary>El texto que va al portapapeles: un renglón por línea; la línea completa, separada por tabulaciones para pegarla en Excel.</summary>
public static class CopiaFilas
{
    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-AR");

    public static string Texto(IEnumerable<DatosFila> filas, CampoFila campo) => string.Join(Environment.NewLine, filas.Select(f => campo switch
    {
        CampoFila.Codigo => f.Codigo.Trim(),
        CampoFila.Descripcion => f.Descripcion.Trim(),
        CampoFila.Proveedor => f.Proveedor ?? "",
        CampoFila.Cantidad => Cantidad(f.Cantidad),
        CampoFila.Precio => Importe(f.Precio),
        _ => string.Join('\t', new[] { f.Codigo.Trim(), f.Descripcion.Trim() }
            .Concat(f.Proveedor is null ? [] : [f.Proveedor])
            .Concat([Cantidad(f.Cantidad), Cantidad(f.Bonificacion), Importe(f.Precio), Importe(f.Total)])),
    }));

    private static string Cantidad(decimal? valor) => valor?.ToString("0.###", Cultura) ?? "";

    private static string Importe(decimal? valor) => valor?.ToString("0.00##", Cultura) ?? "";
}
