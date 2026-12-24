using ErpRepuestos.Contratos.Configuracion;
using QRCoder;
using SkiaSharp;

namespace ErpRepuestos.Client.Impresion;

/// <summary>
/// Dibuja un <see cref="Impreso"/> en hojas A4. El mismo dibujo va al PDF y a las imágenes de la vista preliminar y de la
/// impresora, así lo que se ve es lo que sale.
/// </summary>
public static class DibujanteImpreso
{
    // En puntos (1/72 de pulgada).
    public const float Ancho = 595;
    public const float Alto = 842;
    private const float Margen = 36;
    private const float Derecha = Ancho - Margen;
    private const float AltoPie = 30;
    private const float Renglon = 13;
    private const float AltoQr = 92;

    internal static readonly SKColor Tinta = new(0x1A, 0x1A, 0x1A);
    private static readonly SKColor Suave = new(0x66, 0x66, 0x66);
    internal static readonly SKColor Linea = new(0x99, 0x99, 0x99);
    private static readonly SKColor Fondo = new(0xEE, 0xF1, 0xF5);

    // Arial en Windows; en otros sistemas, lo más parecido que haya.
    internal static readonly SKTypeface Normal = SKTypeface.FromFamilyName("Arial") ?? SKTypeface.Default;
    internal static readonly SKTypeface Negrita = SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold) ?? SKTypeface.Default;

    public static byte[] Pdf(Impreso impreso) => HojasAPdf(impreso.Nombre, Paginar(impreso));

    /// <summary>Cada hoja como PNG.</summary>
    /// <param name="ppp">Puntos por pulgada: 110 alcanza para la pantalla; para la impresora, 300.</param>
    public static IReadOnlyList<byte[]> Imagenes(Impreso impreso, int ppp, int maximo = int.MaxValue) => HojasAImagenes(Paginar(impreso).Take(maximo), ppp);

    internal static byte[] HojasAPdf(string titulo, IReadOnlyList<Action<SKCanvas>> hojas)
    {
        using var flujo = new MemoryStream();
        using (var documento = SKDocument.CreatePdf(flujo, new SKDocumentPdfMetadata { Title = titulo, Creation = DateTime.Now }))
        {
            foreach (var hoja in hojas)
            {
                hoja(documento.BeginPage(Ancho, Alto));
                documento.EndPage();
            }

            documento.Close();
        }

        return flujo.ToArray();
    }

    internal static IReadOnlyList<byte[]> HojasAImagenes(IEnumerable<Action<SKCanvas>> hojas, int ppp)
    {
        var escala = ppp / 72f;
        return hojas.Select(hoja =>
        {
            using var mapa = new SKBitmap((int)Math.Round(Ancho * escala), (int)Math.Round(Alto * escala));
            using (var lienzo = new SKCanvas(mapa))
            {
                lienzo.Clear(SKColors.White);
                lienzo.Scale(escala);
                hoja(lienzo);
            }

            using var datos = mapa.Encode(SKEncodedImageFormat.Png, 90);
            return datos.ToArray();
        }).ToList();
    }

    public static int CantidadPaginas(Impreso impreso) => Paginar(impreso).Count;

    /// <summary>
    /// Reparte el contenido en hojas. Primero se decide qué va en cada una (sin dibujar) y después se dibuja, porque el
    /// "Hoja 1 de N" del pie necesita saber cuántas son.
    /// </summary>
    private static List<Action<SKCanvas>> Paginar(Impreso impreso)
    {
        var hojas = new List<List<Action<SKCanvas>>> { new() };
        var logo = impreso.Empresa.Logo is { Length: > 0 } bytes ? SKBitmap.Decode(bytes) : null;
        var inicio = Encabezado(hojas[0], impreso, logo, completo: true);
        var y = inicio;
        var limite = Alto - Margen - AltoPie;

        void HojaNueva()
        {
            hojas.Add([]);
            y = Encabezado(hojas[^1], impreso, logo, completo: false);
        }

        foreach (var tabla in impreso.Tablas)
        {
            var total = tabla.Columnas.Sum(c => c.Peso);
            var anchos = tabla.Columnas.Select(c => c.Peso / total * (Derecha - Margen)).ToArray();
            var titulo = tabla.Titulo;

            void Titulos()
            {
                var arriba = y;
                hojas[^1].Add(l =>
                {
                    Texto(l, titulo, Margen, arriba + 10, 9, Negrita);
                    Rectangulo(l, Margen, arriba + 15, Derecha, arriba + 31, Fondo);
                    var x = Margen;
                    for (var i = 0; i < anchos.Length; i++)
                    {
                        Celda(l, tabla.Columnas[i], tabla.Columnas[i].Titulo, x, anchos[i], arriba + 26, Negrita);
                        x += anchos[i];
                    }
                });
                y += 35;
            }

            if (y + 35 + Renglon > limite)
            {
                HojaNueva();
            }

            Titulos();
            foreach (var fila in tabla.Filas)
            {
                var celdas = fila.Select((t, i) => tabla.Columnas[i].Derecha ? [t] : Partir(t, anchos[i] - 8, 9)).ToArray();
                var alto = Math.Max(1, celdas.Max(c => c.Count)) * (Renglon - 2) + 3;
                if (y + alto > limite)
                {
                    HojaNueva();
                    Titulos();
                }

                var arriba = y;
                hojas[^1].Add(l =>
                {
                    var x = Margen;
                    for (var i = 0; i < anchos.Length; i++)
                    {
                        for (var r = 0; r < celdas[i].Count; r++)
                        {
                            Celda(l, tabla.Columnas[i], celdas[i][r], x, anchos[i], arriba + 9 + r * (Renglon - 2), Normal);
                        }

                        x += anchos[i];
                    }
                });
                y += alto;
            }

            var debajo = y;
            hojas[^1].Add(l => Raya(l, Margen, debajo + 2, Derecha, debajo + 2));
            y += 12;
        }

        // El QR va al pie de la última hoja: el final se acomoda arriba.
        if (impreso.Autorizacion is not null)
        {
            limite -= AltoQr + 8;
        }

        // Notas a la izquierda y totales a la derecha, siempre juntos.
        var notas = impreso.Notas.SelectMany(n => n.Split('\n')).SelectMany(n => Partir(n.Trim(), 290, 9)).ToList();
        var altoTotales = impreso.Totales.Sum(t => t.Fuerte ? 22f : Renglon + 1);
        var altoFinal = Math.Max(altoTotales, notas.Count * Renglon) + (impreso.Firma is null ? 0 : 60);
        if (y + Math.Min(altoFinal, limite - inicio) > limite)
        {
            HojaNueva();
        }

        var final = y;
        hojas[^1].Add(l =>
        {
            var yt = final;
            foreach (var t in impreso.Totales)
            {
                yt += t.Fuerte ? 22 : Renglon + 1;
                var cuerpo = t.Fuerte ? 13 : 9.5f;
                TextoDerecha(l, t.Titulo, Derecha - 110, yt, t.Fuerte ? 11 : 9.5f, t.Fuerte ? Negrita : Normal, t.Fuerte ? Tinta : Suave);
                TextoDerecha(l, t.Valor, Derecha - 4, yt, cuerpo, t.Fuerte ? Negrita : Normal, Tinta);
            }
        });
        foreach (var nota in notas)
        {
            // Una observación muy larga sigue en otra hoja en vez de pisar el pie.
            if (y + Renglon > limite)
            {
                HojaNueva();
            }

            var linea = y;
            hojas[^1].Add(l => Texto(l, nota, Margen, linea + Renglon, 9, Normal));
            y += Renglon;
        }

        if (impreso.Autorizacion is { } autorizacion)
        {
            hojas[^1].Add(l =>
            {
                Qr(l, autorizacion.Qr, Margen, limite + 6, AltoQr);
                for (var r = 0; r < autorizacion.Renglones.Count; r++)
                {
                    Texto(l, autorizacion.Renglones[r], Margen + AltoQr + 12, limite + 36 + r * Renglon, 9.5f, Negrita);
                }
            });
        }

        if (impreso.Firma is { } firma)
        {
            hojas[^1].Add(l =>
            {
                Raya(l, Derecha - 230, limite - 14, Derecha, limite - 14);
                TextoCentro(l, firma, Derecha - 115, limite - 3, 8, Normal, Suave);
            });
        }

        return hojas.Select((pasos, i) => new Action<SKCanvas>(l =>
        {
            if (impreso.Anulado)
            {
                Anulado(l);
            }

            foreach (var paso in pasos)
            {
                paso(l);
            }

            Pie(l, impreso.Empresa, i + 1, hojas.Count);
        })).ToList();
    }

    /// <summary>Devuelve dónde empieza el detalle. En las hojas siguientes va uno corto.</summary>
    private static float Encabezado(List<Action<SKCanvas>> hoja, Impreso i, SKBitmap? logo, bool completo)
    {
        if (!completo)
        {
            hoja.Add(l =>
            {
                Texto(l, i.Empresa.Nombre, Margen, Margen + 12, 11, Negrita);
                TextoDerecha(l, $"{i.Titulo} {i.Numero}", Derecha, Margen + 12, 11, Negrita, Tinta);
                Raya(l, Margen, Margen + 20, Derecha, Margen + 20);
            });
            return Margen + 30;
        }

        var medio = Ancho / 2;
        var propios = DatosEmpresa(i.Empresa);
        hoja.Add(l =>
        {
            var y = Margen;
            if (logo is not null)
            {
                var escala = Math.Min(170f / logo.Width, 62f / logo.Height);
                using var imagen = SKImage.FromBitmap(logo);
                l.DrawImage(imagen, new SKRect(Margen, y, Margen + logo.Width * escala, y + logo.Height * escala), new SKSamplingOptions(SKCubicResampler.Mitchell));
                y += 66;
            }
            else
            {
                foreach (var parte in Partir(i.Empresa.Nombre, 215, 18, Negrita).Take(2))
                {
                    Texto(l, parte, Margen, y + 18, 18, Negrita);
                    y += 21;
                }

                y += 4;
            }

            foreach (var linea in propios.SelectMany(p => Partir(p, 215, 8)))
            {
                Texto(l, linea, Margen, y + 9, 8, Normal, Suave);
                y += 11;
            }

            if (i.Letra is { } letra)
            {
                using var borde = new SKPaint { Color = Tinta, Style = SKPaintStyle.Stroke, StrokeWidth = 1, IsAntialias = true };
                l.DrawRect(medio - 17, Margen, 34, 34, borde);
                TextoCentro(l, letra, medio, Margen + (i.Autorizacion is null ? 25 : 22), i.Autorizacion is null ? 23 : 20, Negrita, Tinta);
                if (i.Autorizacion is { } a)
                {
                    TextoCentro(l, "CÓD. " + a.CodigoTipo, medio, Margen + 31, 6.5f, Negrita, Tinta);
                }
            }

            var x = medio + 35;
            var yd = Margen + 14;
            foreach (var parte in Partir(i.Titulo, Derecha - x, 15, Negrita))
            {
                Texto(l, parte, x, yd, 15, Negrita);
                yd += 17;
            }

            if (i.Numero.Length > 0)
            {
                Texto(l, "N.º " + i.Numero, x, yd + 1, 12, Negrita);
            }

            yd += 17;
            foreach (var dato in i.Datos)
            {
                Dato(l, dato, x, yd, 62, Derecha);
                yd += Renglon;
            }
        });

        var altoEmpresa = (logo is not null ? 66 : 21 * Math.Min(2, Partir(i.Empresa.Nombre, 215, 18, Negrita).Count) + 4)
            + 11 * propios.Sum(p => Partir(p, 215, 8).Count);
        var altoDatos = 14 + 17 * Partir(i.Titulo, Derecha - medio - 35, 15, Negrita).Count + 17 + Renglon * i.Datos.Count;
        var y0 = Margen + Math.Max(altoEmpresa, altoDatos) + 6;
        if (i.Leyenda is { } leyenda)
        {
            var yl = y0;
            hoja.Add(l => TextoCentro(l, leyenda, medio, yl + 8, 8, Negrita, Suave));
            y0 += 14;
        }

        var titular = y0;
        hoja.Add(l =>
        {
            Raya(l, Margen, titular, Derecha, titular);
            Texto(l, i.TituloTitular, Margen, titular + 13, 9, Negrita);
            var y = titular + 27;
            foreach (var dato in i.TitularIzquierda)
            {
                Dato(l, dato, Margen, y, 72, medio + 80);
                y += Renglon;
            }

            y = titular + 27;
            foreach (var dato in i.TitularDerecha)
            {
                Dato(l, dato, medio + 90, y, 48, Derecha);
                y += Renglon;
            }

            var fondo = titular + 22 + Renglon * Math.Max(i.TitularIzquierda.Count, i.TitularDerecha.Count);
            Raya(l, Margen, fondo, Derecha, fondo);
        });
        return titular + 22 + Renglon * Math.Max(i.TitularIzquierda.Count, i.TitularDerecha.Count) + 8;
    }

    private static List<string> DatosEmpresa(EmpresaDto e)
    {
        string Unir(string separador, params string?[] partes) => string.Join(separador, partes.Where(p => !string.IsNullOrWhiteSpace(p)));
        var lineas = new List<string>
        {
            e.RazonSocial ?? "",
            Unir(" - ", e.Direccion, Unir(" ", e.CodigoPostal is null ? null : $"({e.CodigoPostal})", e.Localidad), e.Provincia),
            Unir(" / ", e.Telefono is null ? null : "Tel. " + e.Telefono, e.Email),
            Unir(" - ", e.Cuit is null ? null : "CUIT " + ArmadorImpresos.FormatoCuit(e.Cuit), e.Cuit is null ? null : ArmadorImpresos.NombreCondicion(e.CondicionIva)),
            Unir(" - ", e.IngresosBrutos is null ? null : "IIBB " + e.IngresosBrutos,
                e.InicioActividades is null ? null : $"Inicio de actividades {e.InicioActividades:dd/MM/yyyy}"),
        };
        return lineas.Where(l => l.Length > 0).ToList();
    }

    private static void Pie(SKCanvas l, EmpresaDto empresa, int hoja, int hojas)
    {
        var y = Alto - Margen - AltoPie + 8;
        Raya(l, Margen, y, Derecha, y);
        var texto = Partir((empresa.Pie ?? "").ReplaceLineEndings(" "), Derecha - Margen - 70, 7.5f).Take(2).ToList();
        for (var i = 0; i < texto.Count; i++)
        {
            Texto(l, texto[i], Margen, y + 10 + i * 9, 7.5f, Normal, Suave);
        }

        TextoDerecha(l, $"Hoja {hoja} de {hojas}", Derecha, y + 10, 7.5f, Normal, Suave);
    }

    private static void Qr(SKCanvas l, string texto, float x, float y, float lado)
    {
        using var generador = new QRCodeGenerator();
        using var codigo = generador.CreateQrCode(texto, QRCodeGenerator.ECCLevel.M);

        // La matriz ya trae el margen blanco que necesita el lector.
        var filas = codigo.ModuleMatrix;
        var modulo = lado / filas.Count;
        using var pintura = new SKPaint { Color = SKColors.Black, IsAntialias = false };
        for (var f = 0; f < filas.Count; f++)
        {
            for (var c = 0; c < filas.Count; c++)
            {
                var desde = c;
                while (c < filas.Count && filas[f][c])
                {
                    c++;
                }

                if (c > desde)
                {
                    l.DrawRect(x + desde * modulo, y + f * modulo, (c - desde) * modulo, modulo, pintura);
                }
            }
        }
    }

    private static void Anulado(SKCanvas l)
    {
        l.Save();
        l.RotateDegrees(-35, Ancho / 2, Alto / 2);
        TextoCentro(l, "ANULADO", Ancho / 2, Alto / 2 + 35, 105, Negrita, new SKColor(0xB4, 0x36, 0x1F, 0x38));
        l.Restore();
    }

    private static void Dato(SKCanvas l, DatoImpreso dato, float x, float y, float anchoTitulo, float hasta)
    {
        Texto(l, dato.Titulo + ":", x, y, 9, Normal, Suave);
        Texto(l, Recortar(dato.Valor, hasta - x - anchoTitulo, 9), x + anchoTitulo, y, 9, Normal);
    }

    private static void Celda(SKCanvas l, ColumnaImpresa columna, string texto, float x, float ancho, float y, SKTypeface letra)
    {
        if (columna.Derecha)
        {
            TextoDerecha(l, texto, x + ancho - 4, y, 9, letra, Tinta);
        }
        else
        {
            Texto(l, texto, x + 4, y, 9, letra);
        }
    }

    internal static float Medir(string texto, float cuerpo, SKTypeface letra)
    {
        using var fuente = new SKFont(letra, cuerpo);
        return fuente.MeasureText(texto);
    }

    /// <summary>Corta en renglones por palabras; una palabra más larga que el ancho se corta por letras.</summary>
    internal static List<string> Partir(string texto, float ancho, float cuerpo, SKTypeface? letra = null)
    {
        letra ??= Normal;
        var renglones = new List<string>();
        var actual = "";
        foreach (var palabra in texto.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var resto = palabra;
            var junto = actual.Length == 0 ? resto : actual + " " + resto;
            if (Medir(junto, cuerpo, letra) <= ancho)
            {
                actual = junto;
                continue;
            }

            if (actual.Length > 0)
            {
                renglones.Add(actual);
            }

            while (resto.Length > 1 && Medir(resto, cuerpo, letra) > ancho)
            {
                var largo = resto.Length - 1;
                while (largo > 1 && Medir(resto[..largo], cuerpo, letra) > ancho)
                {
                    largo--;
                }

                renglones.Add(resto[..largo]);
                resto = resto[largo..];
            }

            actual = resto;
        }

        if (actual.Length > 0)
        {
            renglones.Add(actual);
        }

        return renglones;
    }

    internal static string Recortar(string texto, float ancho, float cuerpo, SKTypeface? letra = null)
    {
        if (Medir(texto, cuerpo, letra ?? Normal) <= ancho)
        {
            return texto;
        }

        while (texto.Length > 1 && Medir(texto + "…", cuerpo, letra ?? Normal) > ancho)
        {
            texto = texto[..^1];
        }

        return texto + "…";
    }

    internal static void Texto(SKCanvas l, string texto, float x, float y, float cuerpo, SKTypeface letra, SKColor? color = null) =>
        Escribir(l, texto, x, y, cuerpo, letra, color ?? Tinta, SKTextAlign.Left);

    internal static void TextoDerecha(SKCanvas l, string texto, float x, float y, float cuerpo, SKTypeface letra, SKColor color) =>
        Escribir(l, texto, x, y, cuerpo, letra, color, SKTextAlign.Right);

    internal static void TextoCentro(SKCanvas l, string texto, float x, float y, float cuerpo, SKTypeface letra, SKColor color) =>
        Escribir(l, texto, x, y, cuerpo, letra, color, SKTextAlign.Center);

    private static void Escribir(SKCanvas l, string texto, float x, float y, float cuerpo, SKTypeface letra, SKColor color, SKTextAlign alineacion)
    {
        using var fuente = new SKFont(letra, cuerpo) { Subpixel = true, Edging = SKFontEdging.Antialias };
        using var tinta = new SKPaint { Color = color, IsAntialias = true };
        l.DrawText(texto, x, y, alineacion, fuente, tinta);
    }

    private static void Raya(SKCanvas l, float x1, float y1, float x2, float y2)
    {
        using var tinta = new SKPaint { Color = Linea, StrokeWidth = 0.7f, IsAntialias = true };
        l.DrawLine(x1, y1, x2, y2, tinta);
    }

    private static void Rectangulo(SKCanvas l, float x1, float y1, float x2, float y2, SKColor color)
    {
        using var tinta = new SKPaint { Color = color };
        l.DrawRect(new SKRect(x1, y1, x2, y2), tinta);
    }
}
