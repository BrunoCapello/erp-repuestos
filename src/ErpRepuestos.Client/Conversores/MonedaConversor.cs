using System.Globalization;
using Avalonia.Data.Converters;

namespace ErpRepuestos.Client.Conversores;

/// <summary>Muestra la moneda que manda la API ("Pesos", "Dolares") como símbolo: "$" o "US$".</summary>
public sealed class MonedaConversor : IValueConverter
{
    public static readonly MonedaConversor Instancia = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        "Dolares" => "US$",
        "Pesos" => "$",
        _ => value,
    };

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
