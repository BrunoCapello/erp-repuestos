using System.Text;

namespace ErpRepuestos.Client.Impresion;

/// <summary>El comprobante en texto simple, con las columnas alineadas, para guardarlo en un .txt.</summary>
public static class TextoImpreso
{
    private const int Ancho = 100;
    private const int Separacion = 2;

    public static string Armar(Impreso i)
    {
        var texto = new StringBuilder();
        void Linea(string s = "") => texto.Append(s.TrimEnd()).Append("\r\n");
        void Datos(IEnumerable<DatoImpreso> datos)
        {
            foreach (var d in datos)
            {
                Linea($"{d.Titulo}: {d.Valor}");
            }
        }

        if (i.Empresa.Nombre.Length > 0)
        {
            Linea(i.Empresa.Nombre);
        }

        Linea(string.Join(' ', new[] { i.Titulo, i.Letra, i.Numero }.Where(s => !string.IsNullOrEmpty(s))));
        if (i.Anulado)
        {
            Linea("ANULADO");
        }

        if (i.Leyenda is not null)
        {
            Linea(i.Leyenda);
        }

        Datos(i.Datos);
        Linea();
        Linea(i.TituloTitular);
        Datos(i.TitularIzquierda.Concat(i.TitularDerecha));
        foreach (var tabla in i.Tablas.Where(t => t.Filas.Count > 0))
        {
            Linea();
            Linea(tabla.Titulo);
            Tabla(tabla, Linea);
        }

        Linea();
        foreach (var t in i.Totales)
        {
            Linea($"{t.Titulo}: {t.Valor}".PadLeft(Ancho));
        }

        foreach (var nota in i.Notas)
        {
            Linea(nota);
        }

        return texto.ToString();
    }

    private static void Tabla(TablaImpresa tabla, Action<string> linea)
    {
        // Cada columna mide lo que ocupa su texto más largo: nada se corta.
        var anchos = tabla.Columnas.Select((c, n) => tabla.Filas.Select(f => f[n]?.Length ?? 0).Append(c.Titulo.Length).Max()).ToArray();
        string Fila(IEnumerable<string?> celdas) => string.Join(new string(' ', Separacion), celdas.Select((s, n) =>
            tabla.Columnas[n].Derecha ? (s ?? "").PadLeft(anchos[n]) : (s ?? "").PadRight(anchos[n])));

        linea(Fila(tabla.Columnas.Select(c => c.Titulo)));
        linea(new string('-', anchos.Sum() + (Separacion * (anchos.Length - 1))));
        foreach (var f in tabla.Filas)
        {
            linea(Fila(f));
        }
    }
}
