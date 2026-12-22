namespace ErpRepuestos.Infrastructure.Comun;

internal static class Imagenes
{
    /// <summary>Si empieza como un PNG o un JPG, sin fiarse del nombre del archivo.</summary>
    public static bool EsImagen(byte[] datos) =>
        datos.AsSpan().StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47]) || datos.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]);
}
