namespace ErpRepuestos.Client.Impresion;

/// <summary>
/// Código de barras Code 128: lo lee cualquier lector y admite letras y números de cualquier largo (un EAN exige 13 dígitos
/// comprados a GS1, que los artículos propios no tienen).
/// </summary>
public static class CodigoBarras
{
    private const int CambioAB = 100;
    private const int InicioB = 104;
    private const int InicioC = 105;
    private const int Fin = 106;

    /// <summary>Ancho de barra, espacio, barra, espacio... de cada símbolo, del 0 al 106 (norma ISO/IEC 15417).</summary>
    private static readonly string[] Simbolos =
    [
        "212222", "222122", "222221", "121223", "121322", "131222", "122213", "122312", "132212", "221213", "221312", "231212", "112232", "122132",
        "122231", "113222", "123122", "123221", "223211", "221132", "221231", "213212", "223112", "312131", "311222", "321122", "321221", "312212",
        "322112", "322211", "212123", "212321", "232121", "111323", "131123", "131321", "112313", "132113", "132311", "211313", "231113", "231311",
        "112133", "112331", "132131", "113123", "113321", "133121", "313121", "211331", "231131", "213113", "213311", "213131", "311123", "311321",
        "331121", "312113", "312311", "332111", "314111", "221411", "431111", "111224", "111422", "121124", "121421", "141122", "141221", "112214",
        "112412", "122114", "122411", "142112", "142211", "241211", "221114", "413111", "241112", "134111", "111242", "121142", "121241", "114212",
        "124112", "124211", "411212", "421112", "421211", "212141", "214121", "412121", "111143", "111341", "131141", "114113", "114311", "411113",
        "411311", "113141", "114131", "311141", "411131", "211412", "211214", "211232", "2331112",
    ];

    /// <summary>Solo letras sin acento, números y signos comunes.</summary>
    public static bool SePuede(string? texto) => !string.IsNullOrEmpty(texto) && texto.All(c => c is >= ' ' and <= '~');

    /// <summary>Anchos en módulos, empezando por una barra y alternando con espacios.</summary>
    public static IReadOnlyList<int> Codificar(string texto)
    {
        if (!SePuede(texto))
        {
            throw new ArgumentException("El texto tiene caracteres que no entran en un código de barras.", nameof(texto));
        }

        var valores = new List<int>();
        var i = 0;
        if (texto.Length >= 4 && texto.All(char.IsAsciiDigit))
        {
            // De a dos dígitos por símbolo: ocupa la mitad. Si son impares, el último va suelto.
            valores.Add(InicioC);
            for (; i + 1 < texto.Length; i += 2)
            {
                valores.Add((texto[i] - '0') * 10 + texto[i + 1] - '0');
            }

            if (i < texto.Length)
            {
                valores.Add(CambioAB);
            }
        }
        else
        {
            valores.Add(InicioB);
        }

        for (; i < texto.Length; i++)
        {
            valores.Add(texto[i] - ' ');
        }

        valores.Add((valores[0] + valores.Skip(1).Select((v, n) => v * (n + 1)).Sum()) % 103);
        valores.Add(Fin);
        return valores.SelectMany(v => Simbolos[v].Select(c => c - '0')).ToList();
    }
}
