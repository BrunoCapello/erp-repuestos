using System.Globalization;

namespace ErpRepuestos.Client.Servicios;

/// <summary>Completa lo que se empezó a escribir con una de las opciones, sin mirar mayúsculas ni acentos.</summary>
public static class Sugerencias
{
    private const CompareOptions Suelto = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;

    private static readonly CompareInfo Comparador = CultureInfo.GetCultureInfo("es-AR").CompareInfo;

    public static bool Contiene(string? opcion, string? texto) => Comparador.IndexOf(opcion ?? "", texto?.Trim() ?? "", Suelto) >= 0;

    /// <summary>La que mejor coincide: la igual, si no la que empieza así, si no la que lo tiene en algún lado. Null: ninguna.</summary>
    /// <param name="buscable">Con qué se compara cada opción.</param>
    public static T? Mejor<T>(IEnumerable<T> opciones, string? texto, Func<T, string> buscable)
        where T : class
    {
        var buscado = texto?.Trim() ?? "";
        if (buscado.Length == 0)
        {
            return null;
        }

        var posibles = opciones.Where(o => Contiene(buscable(o), buscado)).ToList();
        return posibles.FirstOrDefault(o => Comparador.Compare(buscable(o), buscado, Suelto) == 0)
            ?? posibles.FirstOrDefault(o => Comparador.IsPrefix(buscable(o), buscado, Suelto))
            ?? posibles.FirstOrDefault();
    }
}
