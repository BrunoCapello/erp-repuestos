namespace ErpRepuestos.Domain.Comun;

/// <summary>
/// Códigos que ve el usuario (artículos, clientes): solo dígitos, guardados como texto para respetar los ceros
/// adelante, porque en el sistema anterior "0944" y "944" pueden ser registros distintos.
/// </summary>
public static class CodigoVisible
{
    public const int LargoMaximo = 15;

    /// <summary>Solo dígitos, hasta <see cref="LargoMaximo"/>, y no todo ceros.</summary>
    public static bool Valido(string? valor) =>
        !string.IsNullOrEmpty(valor) && valor.Length <= LargoMaximo && valor.All(char.IsAsciiDigit) && valor.Any(c => c != '0');

    /// <summary>Valor numérico, para ordenar, filtrar por rango y calcular el próximo; 0 si no es válido.</summary>
    public static long Numero(string? valor) => Valido(valor) && long.TryParse(valor, out var n) ? n : 0;
}
