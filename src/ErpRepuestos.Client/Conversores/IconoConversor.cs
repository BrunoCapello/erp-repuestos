using System.Globalization;
using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace ErpRepuestos.Client.Conversores;

/// <summary>Convierte la clave de un ícono ("Icono.Ventas") en su geometría, para usarla en un PathIcon.</summary>
public sealed class IconoConversor : IValueConverter
{
    public static readonly IconoConversor Instancia = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string clave && Application.Current!.TryGetResource(clave, null, out var recurso) && recurso is Geometry geometria
            ? geometria
            : null;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
