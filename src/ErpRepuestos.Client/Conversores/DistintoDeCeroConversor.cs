using System.Globalization;
using Avalonia.Data.Converters;

namespace ErpRepuestos.Client.Conversores;

/// <summary>true si el número no es cero (para mostrar un porcentaje solo cuando hay).</summary>
public sealed class DistintoDeCeroConversor : IValueConverter
{
    public static DistintoDeCeroConversor Instancia { get; } = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is decimal d && d != 0;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
