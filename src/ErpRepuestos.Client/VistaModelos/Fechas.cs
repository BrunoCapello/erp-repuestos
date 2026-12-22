namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Los selectores de fecha usan DateTime; la API, DateOnly.</summary>
internal static class Fechas
{
    public static DateOnly? ADia(this DateTime? fecha) => fecha is { } f ? DateOnly.FromDateTime(f) : null;

    public static DateTime? AFecha(this DateOnly? dia) => dia?.ToDateTime(TimeOnly.MinValue);
}
