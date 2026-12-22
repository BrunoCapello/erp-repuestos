using ErpRepuestos.Contratos.Configuracion;
using SkiaSharp;

namespace ErpRepuestos.Client.Impresion;

/// <param name="Barras">Lo que lee el lector: el código de barras del artículo o, si no tiene, su código.</param>
/// <param name="Precio">Ya con formato; null si no va.</param>
public sealed record Etiqueta(string Codigo, string Descripcion, string Barras, string? Precio = null);

/// <summary>Etiquetas acomodadas en planchas A4 autoadhesivas.</summary>
/// <param name="datos">Formato, logo y nombre de la empresa.</param>
/// <param name="primera">En qué etiqueta de la plancha se empieza, contando desde 1: para aprovechar una ya empezada.</param>
public sealed class PlanchaEtiquetas(DatosEtiquetasDto datos, IReadOnlyList<Etiqueta> etiquetas, int primera = 1) : IDocumentoImprimible
{
    private const float PuntosPorMm = 72f / 25.4f;

    /// <summary>Un punto de una impresora de 300 ppp. Las barras miden un número entero de estos puntos para que salgan nítidas.</summary>
    private const float Punto = 72f / 300;

    private readonly FormatoEtiquetasDto formato = datos.Formato;

    public int PorHoja => formato.Columnas * formato.Filas;

    private int Salteadas => Math.Clamp(primera, 1, PorHoja) - 1;

    public int CantidadHojas => (Salteadas + etiquetas.Count + PorHoja - 1) / PorHoja;

    public string Nombre => $"Etiquetas ({etiquetas.Count})";

    public string NombreArchivo => "Etiquetas";

    public byte[] Pdf()
    {
        using var logo = Logo();
        return DibujanteImpreso.HojasAPdf(Nombre, Hojas(logo));
    }

    public IReadOnlyList<byte[]> Imagenes(int ppp)
    {
        using var logo = Logo();
        return DibujanteImpreso.HojasAImagenes(Hojas(logo), ppp);
    }

    /// <summary>La primera hoja, para verla mientras se arma.</summary>
    public byte[]? Muestra(int ppp)
    {
        using var logo = Logo();
        return DibujanteImpreso.HojasAImagenes(Hojas(logo).Take(1), ppp).FirstOrDefault();
    }

    private SKImage? Logo()
    {
        if (!formato.ConLogo || datos.Logo is not { Length: > 0 } bytes)
        {
            return null;
        }

        using var mapa = SKBitmap.Decode(bytes);
        return mapa is null ? null : SKImage.FromBitmap(mapa);
    }

    private List<Action<SKCanvas>> Hojas(SKImage? logo) => Enumerable.Range(0, CantidadHojas).Select(hoja => new Action<SKCanvas>(l =>
    {
        for (var lugar = 0; lugar < PorHoja; lugar++)
        {
            var indice = hoja * PorHoja + lugar - Salteadas;
            if (indice < 0 || indice >= etiquetas.Count)
            {
                continue;
            }

            var x = Mm(formato.Izquierda + lugar % formato.Columnas * (formato.Ancho + formato.EntreColumnas));
            var y = Mm(formato.Arriba + lugar / formato.Columnas * (formato.Alto + formato.EntreFilas));
            Dibujar(l, etiquetas[indice], new SKRect(x, y, x + Mm(formato.Ancho), y + Mm(formato.Alto)), logo);
        }
    })).ToList();

    private static float Mm(decimal milimetros) => (float)milimetros * PuntosPorMm;

    /// <summary>
    /// Arriba el logo y el código, en el medio la descripción y abajo las barras. Los tamaños salen del alto de la etiqueta, así
    /// el mismo dibujo sirve para una de 70 x 37 y para una de 38 x 21.
    /// </summary>
    private void Dibujar(SKCanvas l, Etiqueta e, SKRect r, SKImage? logo)
    {
        if (formato.ConBordes)
        {
            using var borde = new SKPaint { Color = DibujanteImpreso.Linea, Style = SKPaintStyle.Stroke, StrokeWidth = 0.4f };
            l.DrawRect(r, borde);
        }

        l.Save();
        l.ClipRect(r);
        var margen = Math.Clamp(r.Height * 0.07f, 3, 8);
        var (izquierda, derecha, ancho) = (r.Left + margen, r.Right - margen, r.Width - 2 * margen);
        var alto = r.Height - 2 * margen;
        var cuerpoCodigo = Math.Clamp(alto * 0.17f, 7, 15);
        var cuerpo = Math.Clamp(alto * 0.095f, 5, 9);

        var arriba = r.Top + margen;
        DibujanteImpreso.TextoDerecha(l, e.Codigo, derecha, arriba + cuerpoCodigo * 0.85f, cuerpoCodigo, DibujanteImpreso.Negrita, DibujanteImpreso.Tinta);
        var libre = ancho - DibujanteImpreso.Medir(e.Codigo, cuerpoCodigo, DibujanteImpreso.Negrita) - 6;
        if (logo is not null)
        {
            var escala = Math.Min(libre / logo.Width, cuerpoCodigo * 1.25f / logo.Height);
            if (escala > 0)
            {
                l.DrawImage(logo, new SKRect(izquierda, arriba, izquierda + logo.Width * escala, arriba + logo.Height * escala),
                    new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            }
        }
        else if (formato.ConLogo && datos.Empresa.Length > 0 && libre > 20)
        {
            DibujanteImpreso.Texto(l, DibujanteImpreso.Recortar(datos.Empresa, libre, cuerpo), izquierda, arriba + cuerpoCodigo * 0.85f, cuerpo, DibujanteImpreso.Normal);
        }

        var y = arriba + cuerpoCodigo * 1.3f;
        var renglones = DibujanteImpreso.Partir(e.Descripcion, ancho, cuerpo);
        if (renglones.Count > 2)
        {
            renglones = [renglones[0], DibujanteImpreso.Recortar(string.Join(' ', renglones.Skip(1)), ancho, cuerpo)];
        }

        foreach (var renglon in renglones)
        {
            y += cuerpo * 1.15f;
            DibujanteImpreso.Texto(l, renglon, izquierda, y, cuerpo, DibujanteImpreso.Normal);
        }

        var abajo = r.Bottom - margen;
        if (e.Precio is { } precio)
        {
            var cuerpoPrecio = cuerpoCodigo * 0.95f;
            DibujanteImpreso.TextoCentro(l, precio, r.MidX, abajo, cuerpoPrecio, DibujanteImpreso.Negrita, DibujanteImpreso.Tinta);
            abajo -= cuerpoPrecio + 2;
        }

        Barras(l, e.Barras, r, y + cuerpo * 0.6f, abajo);
        l.Restore();
    }

    /// <summary>Si no entra con barras que un lector pueda leer, no se dibuja.</summary>
    private static void Barras(SKCanvas l, string texto, SKRect r, float arriba, float abajo)
    {
        if (!CodigoBarras.SePuede(texto) || abajo - arriba < 8)
        {
            return;
        }

        // El lector necesita 10 módulos en blanco a cada lado. Módulo de 2 a 5 puntos: 0,17 a 0,42 mm.
        var anchos = CodigoBarras.Codificar(texto);
        var total = anchos.Sum();
        var puntos = Math.Min(5, (int)(r.Width / ((total + 20) * Punto)));
        if (puntos < 2)
        {
            return;
        }

        var modulo = puntos * Punto;
        var x = MathF.Round((r.MidX - total * modulo / 2) / Punto) * Punto;
        var (desde, hasta) = (MathF.Round(arriba / Punto) * Punto, MathF.Round(abajo / Punto) * Punto);
        using var tinta = new SKPaint { Color = SKColors.Black, IsAntialias = true };
        for (var i = 0; i < anchos.Count; i++)
        {
            var ancho = anchos[i] * modulo;
            if (i % 2 == 0)
            {
                l.DrawRect(new SKRect(x, desde, x + ancho, hasta), tinta);
            }

            x += ancho;
        }
    }
}
