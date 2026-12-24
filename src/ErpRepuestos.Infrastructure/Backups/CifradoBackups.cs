using System.Buffers.Binary;
using System.Security.Cryptography;

namespace ErpRepuestos.Infrastructure.Backups;

/// <summary>
/// Archivo cifrado con AES-256-GCM, de a bloques para no cargarlo entero en memoria.
/// Encabezado: marca (8) + sal (16) + número al azar (8). Cada bloque: es el último (1) + largo (4) + etiqueta (16) + datos.
/// Cada bloque lleva su número y si es el último: así se nota si falta un pedazo, si está cambiado de lugar o si la clave no es.
/// </summary>
public static class CifradoBackups
{
    public const int LargoSal = 16;

    private const int Vueltas = 600_000;
    private const int LargoAzar = 8;
    private const int LargoEtiqueta = 16;
    private const int LargoBloque = 1024 * 1024;

    private static readonly byte[] Marca = "ERPBK01\n"u8.ToArray();

    /// <summary>La llave que sale de una clave escrita por una persona. Es lento a propósito, para que probar claves cueste.</summary>
    public static byte[] Derivar(string clave, byte[] sal) => Rfc2898DeriveBytes.Pbkdf2(clave, sal, Vueltas, HashAlgorithmName.SHA256, 32);

    public static async Task CifrarAsync(Stream entrada, Stream salida, byte[] llave, byte[] sal, CancellationToken ct = default)
    {
        byte[] encabezado = [.. Marca, .. sal, .. RandomNumberGenerator.GetBytes(LargoAzar)];
        await salida.WriteAsync(encabezado, ct);
        using var aes = new AesGcm(llave, LargoEtiqueta);
        var (actual, siguiente, cifrado) = (new byte[LargoBloque], new byte[LargoBloque], new byte[LargoBloque]);
        var largo = await entrada.ReadAtLeastAsync(actual, LargoBloque, throwOnEndOfStream: false, ct);
        for (var numero = 0; ; numero++)
        {
            var largoSiguiente = largo < LargoBloque ? 0 : await entrada.ReadAtLeastAsync(siguiente, LargoBloque, throwOnEndOfStream: false, ct);
            var ultimo = largoSiguiente == 0;
            var cabeza = Cabeza(ultimo, largo);
            var etiqueta = new byte[LargoEtiqueta];
            aes.Encrypt(Nonce(encabezado, numero), actual.AsSpan(0, largo), cifrado.AsSpan(0, largo), etiqueta, [.. encabezado, .. cabeza]);
            await salida.WriteAsync(cabeza, ct);
            await salida.WriteAsync(etiqueta, ct);
            await salida.WriteAsync(cifrado.AsMemory(0, largo), ct);
            if (ultimo)
            {
                return;
            }

            (actual, siguiente, largo) = (siguiente, actual, largoSiguiente);
        }
    }

    /// <exception cref="InvalidDataException">No es un backup, está dañado o la clave no es.</exception>
    public static async Task DescifrarAsync(Stream entrada, Stream salida, string clave, CancellationToken ct = default)
    {
        try
        {
            var encabezado = new byte[Marca.Length + LargoSal + LargoAzar];
            await entrada.ReadExactlyAsync(encabezado, ct);
            if (!encabezado.AsSpan(0, Marca.Length).SequenceEqual(Marca))
            {
                throw new InvalidDataException("El archivo no es un backup del ERP.");
            }

            using var aes = new AesGcm(Derivar(clave, encabezado[Marca.Length..(Marca.Length + LargoSal)]), LargoEtiqueta);
            var (cabeza, etiqueta, cifrado, claro) = (new byte[5], new byte[LargoEtiqueta], new byte[LargoBloque], new byte[LargoBloque]);
            for (var numero = 0; ; numero++)
            {
                await entrada.ReadExactlyAsync(cabeza, ct);
                await entrada.ReadExactlyAsync(etiqueta, ct);
                var largo = BinaryPrimitives.ReadInt32LittleEndian(cabeza.AsSpan(1));
                if (largo is < 0 or > LargoBloque)
                {
                    throw new InvalidDataException("El backup está dañado.");
                }

                await entrada.ReadExactlyAsync(cifrado.AsMemory(0, largo), ct);
                aes.Decrypt(Nonce(encabezado, numero), cifrado.AsSpan(0, largo), etiqueta, claro.AsSpan(0, largo), [.. encabezado, .. cabeza]);
                await salida.WriteAsync(claro.AsMemory(0, largo), ct);
                if (cabeza[0] == 1)
                {
                    return;
                }
            }
        }
        catch (AuthenticationTagMismatchException e)
        {
            throw new InvalidDataException("La clave no es la de este backup, o el archivo está dañado.", e);
        }
        catch (EndOfStreamException e)
        {
            throw new InvalidDataException("El backup está incompleto.", e);
        }
    }

    private static byte[] Cabeza(bool ultimo, int largo)
    {
        var cabeza = new byte[5];
        cabeza[0] = ultimo ? (byte)1 : (byte)0;
        BinaryPrimitives.WriteInt32LittleEndian(cabeza.AsSpan(1), largo);
        return cabeza;
    }

    private static byte[] Nonce(byte[] encabezado, int numero)
    {
        var nonce = new byte[LargoAzar + sizeof(int)];
        encabezado.AsSpan(^LargoAzar).CopyTo(nonce);
        BinaryPrimitives.WriteInt32LittleEndian(nonce.AsSpan(LargoAzar), numero);
        return nonce;
    }
}
