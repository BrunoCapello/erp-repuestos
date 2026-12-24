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

    public IReadOnlyList<Etiqueta> Etiquetas => etiquetas;

    public int CantidadHojas => (Salteadas + etiquetas.Count + PorHoja - 1) / PorHoja;

    public string Nombre => $"Etiquetas ({etiquetas.Count})";

    public string NombreArchivo => "Etiquetas";

    public byte[] Pdf()
    {
        using var logo = Logo();
        return DibujanteImpreso.HojasAPdf(Nombre, Hojas(logo));
    }

    public IReadOnlyList<byte[]> Imagenes(int ppp, int maximo = int.MaxValue)
    {
        using var logo = Logo();
        return DibujanteImpreso.HojasAImagenes(Hojas(logo).Take(maximo), ppp);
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
    /// Arriba la descripción, abajo a la izquierda las barras con el código al pie y abajo a la derecha el logo. Los tamaños salen
    /// del alto de la etiqueta, así el mismo dibujo sirve para una de 47 x 20,8 y para una de 70 x 37.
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
        var margen = Math.Clamp(r.Height * 0.05f, 2.5f, 8);
        var ancho = r.Width - 2 * margen;
        var cuerpo = Math.Clamp(r.Height * 0.12f, 5, 11);
        var cuerpoCodigo = Math.Clamp(r.Height * 0.18f, 7, 18);

        var renglones = DibujanteImpreso.Partir(e.Descripcion, ancho, cuerpo, DibujanteImpreso.Negrita);
        if (renglones.Count > 2)
        {
            renglones = [renglones[0], DibujanteImpreso.Recortar(string.Join(' ', renglones.Skip(1)), ancho, cuerpo, DibujanteImpreso.Negrita)];
        }

        for (var i = 0; i < renglones.Count; i++)
        {
            DibujanteImpreso.Texto(l, renglones[i], r.Left + margen, r.Top + margen + cuerpo * (0.8f + 1.1f * i), cuerpo, DibujanteImpreso.Negrita);
        }

        // Siempre se deja el lugar de dos renglones: así todas las etiquetas quedan iguales.
        var arriba = r.Top + margen + cuerpo * 2.3f;
        var abajo = r.Bottom - margen;
        var conMarca = formato.ConLogo && (logo is not null || datos.Empresa.Length > 0);
        var hasta = conMarca ? r.Left + r.Width * 0.68f : r.Right;
        if (conMarca && Puntos(e.Barras, hasta - r.Left) == 0 && Puntos(e.Barras, r.Width) > 0)
        {
            (conMarca, hasta) = (false, r.Right); // un código muy largo necesita todo el ancho
        }

        var izquierda = Barras(l, e.Barras, r.Left, hasta, arriba, abajo - cuerpoCodigo * 0.95f) ?? r.Left + margen;
        DibujanteImpreso.Texto(l, e.Codigo, izquierda, abajo, cuerpoCodigo, DibujanteImpreso.Normal);
        if (e.Precio is { } precio)
        {
            var libre = hasta - margen - izquierda - DibujanteImpreso.Medir(e.Codigo, cuerpoCodigo, DibujanteImpreso.Normal) - 5;
            var cuerpoPrecio = cuerpoCodigo * Math.Min(1, libre / DibujanteImpreso.Medir(precio, cuerpoCodigo, DibujanteImpreso.Negrita));
            if (cuerpoPrecio > 3)
            {
                DibujanteImpreso.TextoDerecha(l, precio, hasta - margen, abajo, cuerpoPrecio, DibujanteImpreso.Negrita, DibujanteImpreso.Tinta);
            }
        }

        if (conMarca)
        {
            Marca(l, new SKRect(hasta, arriba, r.Right - margen, abajo), logo, cuerpo);
        }

        l.Restore();
    }

    /// <summary>El logo o, si no hay uno cargado, el nombre de la empresa.</summary>
    private void Marca(SKCanvas l, SKRect lugar, SKImage? logo, float cuerpo)
    {
        if (logo is not null)
        {
            var escala = Math.Min(lugar.Width / logo.Width, lugar.Height / logo.Height);
            var (ancho, alto) = (logo.Width * escala, logo.Height * escala);
            var arriba = lugar.MidY - alto / 2;
            l.DrawImage(logo, new SKRect(lugar.Right - ancho, arriba, lugar.Right, arriba + alto), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            return;
        }

        var renglones = DibujanteImpreso.Partir(datos.Empresa, lugar.Width, cuerpo).Take(3).ToList();
        var y = lugar.MidY - (renglones.Count - 1) * cuerpo * 0.575f + cuerpo * 0.35f;
        foreach (var renglon in renglones)
        {
            DibujanteImpreso.TextoCentro(l, renglon, lugar.MidX, y, cuerpo, DibujanteImpreso.Normal, DibujanteImpreso.Tinta);
            y += cuerpo * 1.15f;
        }
    }

    /// <summary>
    /// Cuántos puntos de impresora mide la barra más fina para entrar en ese ancho: de 2 a 5, o sea 0,17 a 0,42 mm. El lector necesita
    /// 10 módulos en blanco a cada lado. 0 si no entra.
    /// </summary>
    private static int Puntos(string texto, float ancho)
    {
        if (!CodigoBarras.SePuede(texto))
        {
            return 0;
        }

        var puntos = Math.Min(5, (int)(ancho / ((CodigoBarras.Codificar(texto).Sum() + 20) * Punto)));
        return puntos < 2 ? 0 : puntos;
    }

    /// <summary>Si no entra con barras que un lector pueda leer, no se dibuja. Devuelve dónde empieza la primera barra.</summary>
    private static float? Barras(SKCanvas l, string texto, float izquierda, float derecha, float arriba, float abajo)
    {
        var puntos = Puntos(texto, derecha - izquierda);
        if (puntos == 0 || abajo - arriba < 8)
        {
            return null;
        }

        var modulo = puntos * Punto;
        var inicio = MathF.Ceiling((izquierda + 10 * modulo) / Punto) * Punto;
        var (desde, hasta) = (MathF.Round(arriba / Punto) * Punto, MathF.Round(abajo / Punto) * Punto);
        using var tinta = new SKPaint { Color = SKColors.Black, IsAntialias = true };
        var x = inicio;
        var barra = true;
        foreach (var modulos in CodigoBarras.Codificar(texto))
        {
            var ancho = modulos * modulo;
            if (barra)
            {
                l.DrawRect(new SKRect(x, desde, x + ancho, hasta), tinta);
            }

            x += ancho;
            barra = !barra;
        }

        return inicio;
    }
}
