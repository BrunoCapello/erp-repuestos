namespace ErpRepuestos.Domain.Tesoreria;

/// <summary>
/// El número completo de un cheque: banco (3 cifras), sucursal (3) y cheque (8), como sale impreso en el margen.
/// Se escribe con guiones (011-043-12345678) o todo seguido.
/// </summary>
/// <param name="Banco">null si se escribió solo el número del cheque.</param>
public sealed record NumeroCheque(string? Banco, string? Sucursal, string Numero)
{
    public const int LargoCodigo = 3;

    private const int LargoNumero = 8;

    private const int LargoCompleto = LargoCodigo + LargoCodigo + LargoNumero;

    public static NumeroCheque Leer(string? texto)
    {
        var numero = new string((texto ?? "").Where(c => c is not ('-' or ' ' or '.' or '/')).ToArray());
        return numero.Length == LargoCompleto && numero.All(char.IsAsciiDigit)
            ? new(numero[..LargoCodigo], numero[LargoCodigo..(2 * LargoCodigo)], numero[(2 * LargoCodigo)..])
            : new(null, null, numero);
    }

    /// <summary>El número de un banco o de una sucursal, siempre con 3 cifras ("7" es "007"). null: no es un número así.</summary>
    public static string? Codigo(string? texto) =>
        texto?.Trim() is { Length: > 0 and <= LargoCodigo } t && t.All(char.IsAsciiDigit) ? t.PadLeft(LargoCodigo, '0') : null;

    /// <summary>Con banco y sucursal si se conocen los dos; si no, solo el número.</summary>
    public static string Completo(string? banco, string? sucursal, string numero) =>
        banco is null || sucursal is null ? numero : $"{banco}-{sucursal}-{(numero.All(char.IsAsciiDigit) ? numero.PadLeft(LargoNumero, '0') : numero)}";
}
