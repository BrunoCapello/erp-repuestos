using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media.Imaging;

namespace ErpRepuestos.Client.Vistas;

/// <summary>Un PNG o JPG en memoria, para mostrarlo en un Image.</summary>
public sealed class ImagenDeBytes : IValueConverter
{
    public static ImagenDeBytes Unica { get; } = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not byte[] { Length: > 0 } datos)
        {
            return null;
        }

        try
        {
            using var flujo = new MemoryStream(datos);
            return new Bitmap(flujo);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or NotSupportedException)
        {
            return null; // No es una imagen que se pueda leer: la API la va a rechazar al guardar.
        }
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
