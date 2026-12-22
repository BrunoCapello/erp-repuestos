using SkiaSharp;

namespace ErpRepuestos.Client.Servicios;

/// <summary>Prepara una foto para guardarla: así entra una sacada con el celular sin tener que achicarla antes.</summary>
public static class Fotos
{
    public const int LadoMaximo = 1200;

    /// <summary>La foto en JPG, derecha y con el lado más largo de hasta <see cref="LadoMaximo"/> puntos; null si no es una imagen.</summary>
    public static byte[]? Preparar(byte[] original)
    {
        using var datos = SKData.CreateCopy(original);
        using var codec = SKCodec.Create(datos);
        using var leida = codec is null ? null : SKBitmap.Decode(codec);
        if (leida is null)
        {
            return null;
        }

        // El celular guarda la foto acostada y anota cómo girarla.
        var (grados, espejo) = codec!.EncodedOrigin switch
        {
            SKEncodedOrigin.TopRight => (0, true),
            SKEncodedOrigin.BottomRight => (180, false),
            SKEncodedOrigin.BottomLeft => (180, true),
            SKEncodedOrigin.LeftTop => (90, true),
            SKEncodedOrigin.RightTop => (90, false),
            SKEncodedOrigin.RightBottom => (270, true),
            SKEncodedOrigin.LeftBottom => (270, false),
            _ => (0, false),
        };
        var escala = Math.Min(1f, LadoMaximo / (float)Math.Max(leida.Width, leida.Height));
        var (ancho, alto) = (Math.Max(1, (int)Math.Round(leida.Width * escala)), Math.Max(1, (int)Math.Round(leida.Height * escala)));
        var acostada = grados is 90 or 270;
        using var superficie = SKSurface.Create(new SKImageInfo(acostada ? alto : ancho, acostada ? ancho : alto, SKColorType.Rgba8888, SKAlphaType.Premul));
        var lienzo = superficie.Canvas;
        lienzo.Clear(SKColors.White); // un PNG transparente quedaría negro en JPG
        lienzo.Translate((acostada ? alto : ancho) / 2f, (acostada ? ancho : alto) / 2f);
        lienzo.Scale(espejo ? -1 : 1, 1);
        lienzo.RotateDegrees(espejo ? -grados : grados);
        using var imagen = SKImage.FromBitmap(leida);
        lienzo.DrawImage(imagen, SKRect.Create(-ancho / 2f, -alto / 2f, ancho, alto), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        using var final = superficie.Snapshot();
        using var jpg = final.Encode(SKEncodedImageFormat.Jpeg, 85);
        return jpg.ToArray();
    }
}
