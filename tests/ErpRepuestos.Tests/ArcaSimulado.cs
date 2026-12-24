using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Xml.Linq;
using ErpRepuestos.Infrastructure.Arca;

namespace ErpRepuestos.Tests;

/// <summary>
/// Un ARCA de mentira que controla lo mismo que el real (manual de WSFEv1 4.8): firma del pedido de acceso, orden de los campos,
/// numeración, sumas, alícuotas, documento y condición del receptor. Así las pruebas nunca salen a internet.
/// </summary>
public sealed class ArcaSimulado : ITransporteArca
{
    public const string Cuit = "20111111112";

    private static readonly XNamespace Soap = "http://schemas.xmlsoap.org/soap/envelope/";
    private static readonly XNamespace Fe = "http://ar.gov.afip.dif.FEV1/";
    private static readonly string[] Orden =
    [
        "Concepto", "DocTipo", "DocNro", "CbteDesde", "CbteHasta", "CbteFch", "ImpTotal", "ImpTotConc", "ImpNeto", "ImpOpEx", "ImpTrib", "ImpIVA",
        "FchServDesde", "FchServHasta", "FchVtoPago", "MonId", "MonCotiz", "CanMisMonExt", "CondicionIVAReceptorId", "CbtesAsoc", "Tributos", "Iva",
        "Opcionales", "Compradores", "PeriodoAsoc",
    ];

    private readonly Dictionary<(string Tipo, string Punto, long Numero), (XElement Detalle, string Cae)> autorizados = [];

    /// <summary>No contesta nada.</summary>
    public bool Caido { get; set; }

    /// <summary>Autoriza pero la respuesta se pierde, que es el caso más peligroso: el CAE existe y no nos enteramos.</summary>
    public bool PierdeLaRespuesta { get; set; }

    /// <summary>Un cliente que ARCA rechaza.</summary>
    public string? CuitInvalido { get; set; }

    public int Accesos { get; private set; }

    public List<string> Urls { get; } = [];

    public XElement UltimoDetalle { get; private set; } = new("nada");

    public long Ultimo(int tipo, int punto) => autorizados.Keys.Where(k => k.Tipo == $"{tipo}" && k.Punto == $"{punto}").Select(k => k.Numero).DefaultIfEmpty().Max();

    /// <summary>Como si se hubiera facturado desde otro sistema.</summary>
    public void Ocupar(int tipo, int punto, long numero) => autorizados[($"{tipo}", $"{punto}", numero)] = (new XElement(Fe + "FECAEDetRequest",
        new XElement(Fe + "DocTipo", 99), new XElement(Fe + "DocNro", 0), new XElement(Fe + "CbteFch", "20260101"), new XElement(Fe + "ImpTotal", "1.00")), "70000000000001");

    public Task<string> EnviarAsync(string url, string accion, string sobre, CancellationToken ct)
    {
        if (Caido)
        {
            throw new ArcaSinConexionException("ARCA no responde.");
        }

        Urls.Add(url);
        var pedido = XDocument.Parse(sobre).Root!.Element(Soap + "Body")!.Elements().Single();
        var respuesta = url.EndsWith("LoginCms", StringComparison.Ordinal) ? Acceso(pedido) : Facturas(accion, pedido);
        if (PierdeLaRespuesta && accion.EndsWith("FECAESolicitar", StringComparison.Ordinal))
        {
            throw new ArcaSinConexionException("ARCA no responde.");
        }

        return Task.FromResult(new XElement(Soap + "Envelope", new XElement(Soap + "Body", respuesta)).ToString());
    }

    private XElement Acceso(XElement pedido)
    {
        Accesos++;
        var cms = new SignedCms();
        cms.Decode(Convert.FromBase64String(pedido.Value));
        cms.CheckSignature(verifySignatureOnly: true);
        var ticket = XElement.Parse(System.Text.Encoding.UTF8.GetString(cms.ContentInfo.Content));
        Assert.Equal("wsfe", ticket.Element("service")!.Value);
        Assert.Contains(Cuit, cms.SignerInfos[0].Certificate!.Subject, StringComparison.Ordinal);
        XNamespace wsaa = "http://wsaa.view.sua.dvadac.desein.afip.gov";
        var vence = DateTimeOffset.UtcNow.AddHours(12).ToString("yyyy-MM-ddTHH:mm:ss.fffzzz", CultureInfo.InvariantCulture);
        return new XElement(wsaa + "loginCmsResponse", new XElement(wsaa + "loginCmsReturn",
            $"<?xml version=\"1.0\"?><loginTicketResponse version=\"1.0\"><header><expirationTime>{vence}</expirationTime></header><credentials><token>T</token><sign>S</sign></credentials></loginTicketResponse>"));
    }

    private XElement Facturas(string accion, XElement pedido)
    {
        var metodo = pedido.Name.LocalName;
        Assert.Equal(Fe.NamespaceName + metodo, accion);
        if (metodo != "FEDummy")
        {
            var auth = pedido.Element(Fe + "Auth")!;
            Assert.Equal(["Token", "Sign", "Cuit"], auth.Elements().Select(e => e.Name.LocalName));
            Assert.Equal(["T", "S", Cuit], auth.Elements().Select(e => e.Value));
        }

        var resultado = metodo switch
        {
            "FEDummy" => [E("AppServer", "OK"), E("DbServer", "OK"), E("AuthServer", "OK")],
            "FECompUltimoAutorizado" => [E("CbteNro", Ultimo(int.Parse(V(pedido, "CbteTipo"), CultureInfo.InvariantCulture), int.Parse(V(pedido, "PtoVta"), CultureInfo.InvariantCulture)))],
            "FECompConsultar" => Consultar(pedido.Element(Fe + "FeCompConsReq")!),
            "FECAESolicitar" => Solicitar(pedido.Element(Fe + "FeCAEReq")!),
            _ => throw new InvalidOperationException(metodo),
        };
        return new XElement(Fe + (metodo + "Response"), new XElement(Fe + (metodo + "Result"), resultado));
    }

    private XElement[] Consultar(XElement p) =>
        autorizados.TryGetValue((V(p, "CbteTipo"), V(p, "PtoVta"), long.Parse(V(p, "CbteNro"), CultureInfo.InvariantCulture)), out var c)
            ? [new XElement(Fe + "ResultGet", c.Detalle.Elements(), E("Resultado", "A"), E("CodAutorizacion", c.Cae), E("FchVto", "20270110"))]
            : [new XElement(Fe + "Errors", Mensaje("Err", 602, "No existen datos en nuestros registros"))];

    private XElement[] Solicitar(XElement p)
    {
        var cabecera = p.Element(Fe + "FeCabReq")!;
        var d = p.Element(Fe + "FeDetReq")!.Elements().Single();
        UltimoDetalle = d;
        var (tipo, punto, numero) = (V(cabecera, "CbteTipo"), V(cabecera, "PtoVta"), long.Parse(V(d, "CbteDesde"), CultureInfo.InvariantCulture));
        var problemas = Problemas(d, int.Parse(tipo, CultureInfo.InvariantCulture), numero, Ultimo(int.Parse(tipo, CultureInfo.InvariantCulture), int.Parse(punto, CultureInfo.InvariantCulture))).ToList();
        var cae = $"7{RandomNumberGenerator.GetInt32(1_000_000, 9_999_999)}{numero:000000}";
        if (problemas.Count == 0)
        {
            autorizados[(tipo, punto, numero)] = (d, cae);
        }

        var ok = problemas.Count == 0;
        return
        [
            new XElement(Fe + "FeCabResp", E("Resultado", ok ? "A" : "R")),
            new XElement(Fe + "FeDetResp", new XElement(Fe + "FECAEDetResponse", E("Resultado", ok ? "A" : "R"),
                ok ? null : new XElement(Fe + "Observaciones", problemas.Select(x => Mensaje("Obs", x.Codigo, x.Texto))),
                E("CAE", ok ? cae : ""), E("CAEFchVto", ok ? "20270110" : ""))),
        ];
    }

    private IEnumerable<(int Codigo, string Texto)> Problemas(XElement d, int tipo, long numero, long ultimo)
    {
        var campos = d.Elements().Select(e => Array.IndexOf(Orden, e.Name.LocalName)).ToList();
        Assert.DoesNotContain(-1, campos);
        Assert.Equal(campos.Order(), campos);

        if (numero != ultimo + 1)
        {
            yield return (10016, "El número no es el próximo a autorizar");
        }

        var (total, neto, iva, exento, tributos) = (N(d, "ImpTotal"), N(d, "ImpNeto"), N(d, "ImpIVA"), N(d, "ImpOpEx"), N(d, "ImpTrib"));
        if (Math.Abs(total - neto - iva - exento - tributos) > 0.01m)
        {
            yield return (10048, "El total no es la suma");
        }

        var alicuotas = d.Element(Fe + "Iva")?.Elements().ToList() ?? [];
        if (alicuotas.Sum(a => N(a, "BaseImp")) != neto || alicuotas.Sum(a => N(a, "Importe")) != iva)
        {
            yield return (10061, "Las alícuotas no suman el neto y el IVA");
        }

        if (alicuotas.Any(a => Math.Abs((N(a, "BaseImp") * (V(a, "Id") == "5" ? 0.21m : 0.105m)) - N(a, "Importe")) > 0.01m))
        {
            yield return (10051, "El importe de la alícuota no corresponde a su base");
        }

        if (tributos != (d.Element(Fe + "Tributos")?.Elements().Sum(t => N(t, "Importe")) ?? 0))
        {
            yield return (10029, "Los tributos no suman");
        }

        var (docTipo, doc, condicion) = (V(d, "DocTipo"), V(d, "DocNro"), V(d, "CondicionIVAReceptorId"));
        var letraA = tipo is 1 or 2 or 3;
        if (letraA && docTipo != "80")
        {
            yield return (10013, "Para clase A el documento tiene que ser CUIT");
        }

        if (docTipo == "99" && doc != "0" || docTipo != "99" && doc == "0")
        {
            yield return (10015, "Documento inválido");
        }

        if (doc == CuitInvalido)
        {
            yield return (10015, "El CUIT del receptor no está activo");
        }

        if (letraA != (condicion is "1" or "6"))
        {
            yield return (10243, "La condición frente al IVA del receptor no es válida para la clase de comprobante");
        }

        if (tipo is not (1 or 6) && d.Element(Fe + "CbtesAsoc") is null == (d.Element(Fe + "PeriodoAsoc") is null))
        {
            yield return (10197, "Falta el comprobante asociado o el período");
        }

        var fecha = DateTime.ParseExact(V(d, "CbteFch"), "yyyyMMdd", CultureInfo.InvariantCulture);
        if (Math.Abs((DateTime.Today - fecha).TotalDays) > 5)
        {
            yield return (10016, "La fecha está fuera de rango");
        }
    }

    /// <summary>Un certificado como los de ARCA, inventado, y su clave.</summary>
    public static (byte[] Certificado, byte[] Clave) Certificado(string cuit = Cuit, int diasQueVale = 365)
    {
        using var rsa = RSA.Create(2048);
        var pedido = new CertificateRequest($"CN=prueba, SERIALNUMBER=CUIT {cuit}", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var c = pedido.CreateSelfSigned(DateTimeOffset.Now.AddDays(-400), DateTimeOffset.Now.AddDays(diasQueVale));
        return (System.Text.Encoding.ASCII.GetBytes(c.ExportCertificatePem()), System.Text.Encoding.ASCII.GetBytes(rsa.ExportPkcs8PrivateKeyPem()));
    }

    private static XElement Mensaje(string nombre, int codigo, string texto) => new(Fe + nombre, E("Code", codigo), E("Msg", texto));

    private static XElement E(string nombre, object valor) => new(Fe + nombre, valor);

    private static string V(XElement e, string nombre) => e.Element(Fe + nombre)!.Value;

    private static decimal N(XElement e, string nombre) => decimal.Parse(V(e, nombre), CultureInfo.InvariantCulture);
}
