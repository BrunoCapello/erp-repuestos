using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Text.RegularExpressions;
using ErpRepuestos.Domain.Configuracion;

namespace ErpRepuestos.Infrastructure.Arca;

/// <summary>Configuración de ARCA (sección "Erp:Arca" de appsettings).</summary>
public sealed class OpcionesArca
{
    public const string Seccion = "Erp:Arca";

    /// <summary>Dónde quedan el certificado y su clave, en la PC del servidor. Vacío: la carpeta de datos del usuario que lo corre.</summary>
    public string Carpeta { get; set; } = "";

    /// <summary>Cuánto se espera a ARCA al facturar. Tiene que ser menos que lo que espera el programa cliente.</summary>
    public int SegundosEspera { get; set; } = 10;

    public string CarpetaEfectiva => Carpeta.Length > 0
        ? Carpeta
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create), "ErpRepuestos", "arca");

    internal static string UrlAcceso(AmbienteArca a) => a == AmbienteArca.Produccion
        ? "https://wsaa.afip.gov.ar/ws/services/LoginCms"
        : "https://wsaahomo.afip.gov.ar/ws/services/LoginCms";

    internal static string UrlFacturas(AmbienteArca a) => a == AmbienteArca.Produccion
        ? "https://servicios1.afip.gov.ar/wsfev1/service.asmx"
        : "https://wswhomo.afip.gov.ar/wsfev1/service.asmx";
}

/// <summary>El permiso que da ARCA por unas horas. Hay que reusarlo: no entrega otro mientras siga vigente.</summary>
internal sealed record TicketArca(string Token, string Sign, DateTimeOffset Vence);

/// <summary>
/// El certificado, su clave privada y el permiso vigente, en archivos de la PC del servidor. No van a la base, así tampoco van a los
/// backups ni a la auditoría, y la clave no sale nunca por la API.
/// </summary>
public sealed partial class AlmacenArca(OpcionesArca opciones)
{
    private string Ruta(AmbienteArca ambiente, string extension) =>
        Path.Combine(opciones.CarpetaEfectiva, ambiente.ToString().ToLowerInvariant() + extension);

    /// <summary>null si no se cargó.</summary>
    public X509Certificate2? Certificado(AmbienteArca ambiente)
    {
        var ruta = Ruta(ambiente, ".pem");
        if (!File.Exists(ruta))
        {
            return null;
        }

        var pem = File.ReadAllText(ruta);
        return X509Certificate2.CreateFromPem(pem, pem);
    }

    /// <returns>Qué está mal, o null si quedó guardado.</returns>
    /// <param name="certificado">.crt o .pem, o un .pfx/.p12 con la clave adentro.</param>
    /// <param name="clave">.key, si no viene en el mismo archivo.</param>
    public string? Guardar(AmbienteArca ambiente, byte[] certificado, byte[]? clave, string? contrasena, string? cuitEmpresa, DateTimeOffset ahora)
    {
        X509Certificate2 conClave;
        try
        {
            // Sin .key se prueba con la que se creó acá mismo para pedir el certificado.
            var nueva = Ruta(ambiente, ".nueva.key");
            conClave = Leer(certificado, clave is { Length: > 0 } ? clave : File.Exists(nueva) ? File.ReadAllBytes(nueva) : null, contrasena);
        }
        catch (ErrorDeCertificado e)
        {
            return e.Message;
        }
        catch (Exception e) when (e is CryptographicException or ArgumentException)
        {
            return "No se pudo leer. Revisá que sean el certificado (.crt) y la clave privada (.key) que van juntos, y la contraseña si tienen.";
        }

        using (conClave)
        {
            if (conClave.NotAfter < ahora.LocalDateTime)
            {
                return $"El certificado venció el {conClave.NotAfter:dd/MM/yyyy}: hay que sacar uno nuevo en ARCA.";
            }

            if (Cuit(conClave) is { } cuit && cuitEmpresa is not null && cuit != cuitEmpresa)
            {
                return $"El certificado es del CUIT {cuit} y la empresa tiene cargado {cuitEmpresa}.";
            }

            var pem = conClave.ExportCertificatePem() + "\n" + ClaveEnTexto(conClave) + "\n";
            Escribir(Ruta(ambiente, ".pem"), pem);
            File.Delete(Ruta(ambiente, ".ticket"));
            File.Delete(Ruta(ambiente, ".nueva.key"));
        }

        return null;
    }

    /// <summary>
    /// Crea la clave privada en esta PC y arma el pedido de certificado (.csr) que se sube a ARCA. Así la clave no viaja nunca:
    /// a ARCA va solo el pedido, y ARCA devuelve el .crt. Pedir otro descarta la clave del anterior.
    /// </summary>
    public string CrearPedido(AmbienteArca ambiente, string cuit, string empresa)
    {
        using var rsa = RSA.Create(2048);
        var nombre = new X500DistinguishedNameBuilder();
        nombre.AddCountryOrRegion("AR");
        nombre.AddOrganizationName(empresa);
        nombre.AddCommonName("erp-repuestos");
        nombre.Add("2.5.4.5", $"CUIT {cuit}", System.Formats.Asn1.UniversalTagNumber.PrintableString);
        var pedido = new CertificateRequest(nombre.Build(), rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        Escribir(Ruta(ambiente, ".nueva.key"), rsa.ExportPkcs8PrivateKeyPem());
        return pedido.CreateSigningRequestPem();
    }

    /// <summary>Se armó un pedido y falta cargar el certificado que da ARCA.</summary>
    public bool EsperaCertificado(AmbienteArca ambiente) => File.Exists(Ruta(ambiente, ".nueva.key"));

    public void Borrar(AmbienteArca ambiente)
    {
        File.Delete(Ruta(ambiente, ".pem"));
        File.Delete(Ruta(ambiente, ".ticket"));
    }

    /// <summary>El CUIT que ARCA pone en el certificado ("SERIALNUMBER=CUIT 20111111112").</summary>
    public static string? Cuit(X509Certificate2 certificado) =>
        CuitDelCertificado().Match(certificado.Subject) is { Success: true } m ? m.Groups[1].Value : null;

    internal TicketArca? Ticket(AmbienteArca ambiente)
    {
        try
        {
            var ruta = Ruta(ambiente, ".ticket");
            return File.Exists(ruta) ? JsonSerializer.Deserialize<TicketArca>(File.ReadAllText(ruta)) : null;
        }
        catch (JsonException)
        {
            return null; // quedó a medio escribir: se pide otro
        }
    }

    internal void Guardar(AmbienteArca ambiente, TicketArca ticket) => Escribir(Ruta(ambiente, ".ticket"), JsonSerializer.Serialize(ticket));

    private static X509Certificate2 Leer(byte[] certificado, byte[]? clave, string? contrasena)
    {
        if (X509Certificate2.GetCertContentType(certificado) == X509ContentType.Pkcs12)
        {
            var pfx = X509CertificateLoader.LoadPkcs12(certificado, contrasena, X509KeyStorageFlags.Exportable);
            return pfx.GetRSAPrivateKey() is not null ? pfx : throw new ErrorDeCertificado("Ese archivo no trae la clave privada.");
        }

        using var solo = X509CertificateLoader.LoadCertificate(certificado);
        if (clave is not { Length: > 0 })
        {
            throw new ErrorDeCertificado("Falta la clave privada: es el archivo .key que se creó antes de pedir el certificado.");
        }

        using var rsa = RSA.Create();
        var texto = System.Text.Encoding.ASCII.GetString(clave);
        if (texto.Contains("ENCRYPTED", StringComparison.Ordinal))
        {
            if (string.IsNullOrEmpty(contrasena))
            {
                throw new ErrorDeCertificado("La clave privada tiene contraseña: escribila.");
            }

            rsa.ImportFromEncryptedPem(texto, contrasena);
        }
        else
        {
            rsa.ImportFromPem(texto);
        }

        try
        {
            return solo.CopyWithPrivateKey(rsa);
        }
        catch (ArgumentException)
        {
            throw new ErrorDeCertificado("La clave privada no es la de ese certificado.");
        }
    }

    /// <summary>Windows no deja exportar en claro la clave de un .pfx: se la pasa cifrada a otra, que sí.</summary>
    private static string ClaveEnTexto(X509Certificate2 certificado)
    {
        using var original = certificado.GetRSAPrivateKey()!;
        var paso = RandomNumberGenerator.GetBytes(32);
        var cifrada = original.ExportEncryptedPkcs8PrivateKey(paso, new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 1000));
        using var copia = RSA.Create();
        copia.ImportEncryptedPkcs8PrivateKey(paso, cifrada, out _);
        return copia.ExportPkcs8PrivateKeyPem();
    }

    private void Escribir(string ruta, string texto)
    {
        var carpeta = opciones.CarpetaEfectiva;
        var temporal = ruta + ".tmp";
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(carpeta); // la de datos del usuario ya la ve solo él
            File.WriteAllText(temporal, texto);
        }
        else
        {
            Directory.CreateDirectory(carpeta, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            using var archivo = new FileStream(temporal, new FileStreamOptions
            {
                Mode = FileMode.Create, Access = FileAccess.Write, UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
            });
            using var escritor = new StreamWriter(archivo);
            escritor.Write(texto);
        }

        File.Move(temporal, ruta, overwrite: true);
    }

    [GeneratedRegex(@"CUIT\s*(\d{11})")]
    private static partial Regex CuitDelCertificado();

    private sealed class ErrorDeCertificado(string mensaje) : Exception(mensaje);
}
