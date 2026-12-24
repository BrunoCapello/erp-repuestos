using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using ErpRepuestos.Domain.Configuracion;

namespace ErpRepuestos.Infrastructure.Arca;

/// <summary>ARCA contestó que no, con el motivo.</summary>
public sealed class ArcaRechazoException(string mensaje) : Exception(mensaje);

/// <summary>Un comprobante como lo pide ARCA: importes siempre en positivo y en pesos.</summary>
/// <param name="Tipo">Código de ARCA: 1 factura A, 6 factura B...</param>
/// <param name="DocTipo">80 CUIT, 96 DNI, 99 sin identificar (con número 0).</param>
/// <param name="CondicionIva">Condición frente al IVA de quien recibe: es obligatoria desde el 1/12/2026.</param>
/// <param name="Asociado">En las notas de crédito y débito, la factura que corrigen. Si no hay una, va <paramref name="Periodo"/>.</param>
internal sealed record PedidoCae(
    int Tipo, int PuntoVenta, long Numero, DateOnly Fecha, int DocTipo, long DocNumero, int CondicionIva,
    decimal Total, decimal Neto, decimal Exento, decimal Iva, decimal Tributos,
    IReadOnlyList<(int Id, decimal Base, decimal Importe)> Alicuotas,
    (int Tipo, int PuntoVenta, long Numero, DateOnly Fecha)? Asociado, (DateOnly Desde, DateOnly Hasta)? Periodo);

/// <param name="Observaciones">Avisos de ARCA que no impiden autorizar.</param>
internal sealed record CaeOtorgado(string Cae, DateOnly Vence, string? Observaciones);

/// <summary>Lo que ARCA tiene registrado con un número.</summary>
internal sealed record ComprobanteEnArca(string Cae, DateOnly Vence, DateOnly Fecha, int DocTipo, long DocNumero, decimal Total);

/// <summary>
/// Los dos servicios de ARCA que hacen falta: WSAA (da el permiso con el certificado) y WSFEv1 (autoriza las facturas).
/// Sigue el manual de WSFEv1 versión 4.8 y la especificación de WSAA 1.2.2.
/// </summary>
public sealed class ClienteArca(ITransporteArca transporte, AlmacenArca almacen, TimeProvider reloj)
{
    private const string Servicio = "wsfe";
    private const int SinDatos = 602;

    private static readonly XNamespace Soap = "http://schemas.xmlsoap.org/soap/envelope/";
    private static readonly XNamespace Fe = "http://ar.gov.afip.dif.FEV1/";
    private static readonly XNamespace Wsaa = "http://wsaa.view.sua.dvadac.desein.afip.gov";

    /// <summary>De a uno: si dos piden permiso a la vez, ARCA rechaza al segundo.</summary>
    private readonly SemaphoreSlim turno = new(1, 1);

    /// <summary>Si los servidores de ARCA están funcionando. No hace falta certificado.</summary>
    internal async Task<bool> FuncionaAsync(AmbienteArca ambiente, CancellationToken ct)
    {
        var r = await LlamarAsync(ambiente, "FEDummy", [], ct);
        return new[] { "AppServer", "DbServer", "AuthServer" }.All(s => Texto(r, s) == "OK");
    }

    internal async Task<long> UltimoAsync(AmbienteArca ambiente, string cuit, int puntoVenta, int tipo, CancellationToken ct)
    {
        var r = await LlamarAsync(ambiente, "FECompUltimoAutorizado", [await AuthAsync(ambiente, cuit, ct), E("PtoVta", puntoVenta), E("CbteTipo", tipo)], ct);
        Revisar(r);
        return long.Parse(Texto(r, "CbteNro") ?? throw Ilegible(), CultureInfo.InvariantCulture);
    }

    /// <summary>null si ARCA no tiene ninguno con ese número.</summary>
    internal async Task<ComprobanteEnArca?> ConsultarAsync(AmbienteArca ambiente, string cuit, int puntoVenta, int tipo, long numero, CancellationToken ct)
    {
        var r = await LlamarAsync(ambiente, "FECompConsultar",
            [await AuthAsync(ambiente, cuit, ct), new XElement(Fe + "FeCompConsReq", E("CbteTipo", tipo), E("CbteNro", numero), E("PtoVta", puntoVenta))], ct);
        if (Mensajes(r, "Err").Any(e => e.Codigo == SinDatos))
        {
            return null;
        }

        Revisar(r);
        var d = r.Element(Fe + "ResultGet") ?? throw Ilegible();
        return new ComprobanteEnArca(
            Texto(d, "CodAutorizacion") ?? throw Ilegible(), Dia(Texto(d, "FchVto")), Dia(Texto(d, "CbteFch")),
            int.Parse(Texto(d, "DocTipo") ?? "0", CultureInfo.InvariantCulture), long.Parse(Texto(d, "DocNro") ?? "0", CultureInfo.InvariantCulture),
            decimal.Parse(Texto(d, "ImpTotal") ?? "0", NumberStyles.Float, CultureInfo.InvariantCulture));
    }

    /// <exception cref="ArcaRechazoException">No se autorizó: el número queda libre.</exception>
    internal async Task<CaeOtorgado> SolicitarAsync(AmbienteArca ambiente, string cuit, PedidoCae p, CancellationToken ct)
    {
        var detalle = new XElement(Fe + "FECAEDetRequest",
            E("Concepto", 1), // productos
            E("DocTipo", p.DocTipo), E("DocNro", p.DocNumero), E("CbteDesde", p.Numero), E("CbteHasta", p.Numero), E("CbteFch", Dia(p.Fecha)),
            E("ImpTotal", p.Total), E("ImpTotConc", 0), E("ImpNeto", p.Neto), E("ImpOpEx", p.Exento), E("ImpTrib", p.Tributos), E("ImpIVA", p.Iva),
            E("MonId", "PES"), E("MonCotiz", 1), E("CondicionIVAReceptorId", p.CondicionIva));

        // El orden importa: ARCA ignora sin avisar lo que viene fuera de lugar.
        if (p.Asociado is { } a)
        {
            detalle.Add(new XElement(Fe + "CbtesAsoc", new XElement(Fe + "CbteAsoc",
                E("Tipo", a.Tipo), E("PtoVta", a.PuntoVenta), E("Nro", a.Numero), E("Cuit", cuit), E("CbteFch", Dia(a.Fecha)))));
        }

        if (p.Tributos != 0)
        {
            const int impuestosInternos = 4;
            detalle.Add(new XElement(Fe + "Tributos", new XElement(Fe + "Tributo",
                E("Id", impuestosInternos), E("Desc", "Impuestos internos"), E("BaseImp", p.Neto + p.Exento), E("Alic", 0), E("Importe", p.Tributos))));
        }

        if (p.Alicuotas.Count > 0)
        {
            detalle.Add(new XElement(Fe + "Iva", p.Alicuotas.Select(i =>
                new XElement(Fe + "AlicIva", E("Id", i.Id), E("BaseImp", i.Base), E("Importe", i.Importe)))));
        }

        if (p.Asociado is null && p.Periodo is { } periodo)
        {
            detalle.Add(new XElement(Fe + "PeriodoAsoc", E("FchDesde", Dia(periodo.Desde)), E("FchHasta", Dia(periodo.Hasta))));
        }

        var r = await LlamarAsync(ambiente, "FECAESolicitar",
        [
            await AuthAsync(ambiente, cuit, ct),
            new XElement(Fe + "FeCAEReq",
                new XElement(Fe + "FeCabReq", E("CantReg", 1), E("PtoVta", p.PuntoVenta), E("CbteTipo", p.Tipo)),
                new XElement(Fe + "FeDetReq", detalle)),
        ], ct);
        var respuesta = r.Descendants(Fe + "FECAEDetResponse").FirstOrDefault();
        var avisos = Mensajes(r, "Obs");
        if (respuesta is not null && Texto(respuesta, "Resultado") == "A" && Texto(respuesta, "CAE") is { Length: > 0 } cae)
        {
            return new CaeOtorgado(cae, Dia(Texto(respuesta, "CAEFchVto")), avisos.Count == 0 ? null : Unir(avisos));
        }

        var motivos = Mensajes(r, "Err").Concat(avisos).ToList();
        throw motivos.Count > 0 ? new ArcaRechazoException(Unir(motivos)) : Ilegible();
    }

    // ---------- Permiso (WSAA) ----------

    private async Task<XElement> AuthAsync(AmbienteArca ambiente, string cuit, CancellationToken ct)
    {
        var t = await TicketAsync(ambiente, ct);
        return new XElement(Fe + "Auth", E("Token", t.Token), E("Sign", t.Sign), E("Cuit", cuit));
    }

    internal async Task<TicketArca> TicketAsync(AmbienteArca ambiente, CancellationToken ct)
    {
        try
        {
            await turno.WaitAsync(ct);
        }
        catch (OperationCanceledException e)
        {
            throw new ArcaSinConexionException("ARCA no responde.", e);
        }

        try
        {
            var ahora = reloj.GetUtcNow();
            if (almacen.Ticket(ambiente) is { } vigente && vigente.Vence > ahora.AddMinutes(5))
            {
                return vigente;
            }

            using var certificado = almacen.Certificado(ambiente) ?? throw new ArcaRechazoException("Falta cargar el certificado de ARCA.");
            if (certificado.NotAfter < ahora.LocalDateTime)
            {
                throw new ArcaRechazoException($"El certificado de ARCA venció el {certificado.NotAfter:dd/MM/yyyy}: hay que sacar uno nuevo y cargarlo.");
            }

            var sobre = Sobre(new XElement(Wsaa + "loginCms", new XElement(Wsaa + "in0", Firmar(certificado, ahora))));
            var respuesta = Cuerpo(await transporte.EnviarAsync(OpcionesArca.UrlAcceso(ambiente), "", sobre, ct));
            if (respuesta.Name == Soap + "Fault")
            {
                throw FallaDeAcceso(respuesta);
            }

            var interno = XDocument.Parse(respuesta.Value);
            string Valor(string nombre) => interno.Descendants(nombre).FirstOrDefault()?.Value ?? throw Ilegible();
            var ticket = new TicketArca(Valor("token"), Valor("sign"), XmlConvert.ToDateTimeOffset(Valor("expirationTime")));
            almacen.Guardar(ambiente, ticket);
            return ticket;
        }
        catch (XmlException e)
        {
            throw new ArcaSinConexionException("ARCA contestó algo que no se entiende.", e);
        }
        finally
        {
            turno.Release();
        }
    }

    /// <summary>El pedido de permiso, firmado con la clave privada (CMS en base 64).</summary>
    private static string Firmar(X509Certificate2 certificado, DateTimeOffset ahora)
    {
        // Hora argentina, y con unos minutos de margen por si el reloj de la PC está adelantado.
        var local = ahora.ToOffset(TimeSpan.FromHours(-3));
        string Hora(DateTimeOffset h) => h.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture);
        var pedido = new XElement("loginTicketRequest", new XAttribute("version", "1.0"),
            new XElement("header",
                new XElement("uniqueId", ahora.ToUnixTimeSeconds()),
                new XElement("generationTime", Hora(local.AddMinutes(-10))),
                new XElement("expirationTime", Hora(local.AddMinutes(10)))),
            new XElement("service", Servicio));
        var cms = new SignedCms(new ContentInfo(Encoding.UTF8.GetBytes(pedido.ToString(SaveOptions.DisableFormatting))));
        cms.ComputeSignature(new CmsSigner(SubjectIdentifierType.IssuerAndSerialNumber, certificado)
        {
            IncludeOption = X509IncludeOption.EndCertOnly,
            DigestAlgorithm = new Oid("2.16.840.1.101.3.4.2.1"), // SHA-256
        });
        return Convert.ToBase64String(cms.Encode());
    }

    private static Exception FallaDeAcceso(XElement falla)
    {
        var codigo = falla.Element("faultcode")?.Value ?? "";
        var detalle = falla.Element("faultstring")?.Value ?? "";
        bool Es(string parte) => codigo.Contains(parte, StringComparison.Ordinal);
        return
            Es("wsaa.") || Es("wsn.unavailable") ? new ArcaSinConexionException($"El acceso a ARCA no está funcionando ({detalle}).") :
            Es("notAuthorized") ? new ArcaRechazoException("ARCA no autoriza a este certificado a facturar: falta asociarlo al servicio \"Facturación Electrónica\" en el Administrador de Relaciones.") :
            Es("alreadyAuthenticated") ? new ArcaRechazoException("ARCA ya le dio un permiso a este certificado desde otro programa (vale hasta 12 horas) y no entrega otro mientras tanto. Conviene usar un certificado propio para este sistema.") :
            Es("cert.untrusted") ? new ArcaRechazoException("El certificado no es de este ambiente: los de prueba y los reales son distintos.") :
            Es("cert.expired") ? new ArcaRechazoException("El certificado de ARCA está vencido.") :
            Es("generationTime") || Es("expirationTime") ? new ArcaRechazoException("La hora de la PC del servidor está mal: corregila y probá otra vez.") :
            new ArcaRechazoException($"ARCA no aceptó el certificado: {detalle} ({codigo}).");
    }

    // ---------- SOAP ----------

    private async Task<XElement> LlamarAsync(AmbienteArca ambiente, string metodo, IEnumerable<XElement> parametros, CancellationToken ct)
    {
        try
        {
            var cuerpo = Cuerpo(await transporte.EnviarAsync(
                OpcionesArca.UrlFacturas(ambiente), Fe.NamespaceName + metodo, Sobre(new XElement(Fe + metodo, parametros)), ct));
            if (cuerpo.Name == Soap + "Fault")
            {
                throw new ArcaSinConexionException($"ARCA falló: {cuerpo.Element("faultstring")?.Value}");
            }

            return cuerpo.Element(Fe + (metodo + "Result")) ?? throw Ilegible();
        }
        catch (XmlException e)
        {
            throw new ArcaSinConexionException("ARCA contestó algo que no se entiende.", e);
        }
    }

    private static string Sobre(XElement contenido) =>
        "<?xml version=\"1.0\" encoding=\"utf-8\"?>" + new XElement(Soap + "Envelope", new XElement(Soap + "Body", contenido)).ToString(SaveOptions.DisableFormatting);

    private static XElement Cuerpo(string respuesta) =>
        XDocument.Parse(respuesta).Root?.Element(Soap + "Body")?.Elements().FirstOrDefault() ?? throw Ilegible();

    private static ArcaSinConexionException Ilegible() => new("ARCA contestó algo que no se entiende.");

    private static void Revisar(XElement r)
    {
        var errores = Mensajes(r, "Err");
        if (errores.Count > 0)
        {
            throw new ArcaRechazoException(Unir(errores));
        }
    }

    private static List<(int Codigo, string Texto)> Mensajes(XElement r, string nombre) => r.Descendants(Fe + nombre)
        .Select(e => (int.TryParse(Texto(e, "Code"), out var c) ? c : 0, (Texto(e, "Msg") ?? "").Trim())).ToList();

    private static string Unir(IEnumerable<(int Codigo, string Texto)> mensajes) => string.Join(" ", mensajes.Select(m => $"{m.Texto} (código {m.Codigo})."));

    private static string? Texto(XElement padre, string nombre) => padre.Element(Fe + nombre)?.Value;

    private static XElement E(string nombre, object valor) =>
        new(Fe + nombre, valor is decimal d ? d.ToString("0.00", CultureInfo.InvariantCulture) : Convert.ToString(valor, CultureInfo.InvariantCulture));

    private static string Dia(DateOnly d) => d.ToString("yyyyMMdd", CultureInfo.InvariantCulture);

    private static DateOnly Dia(string? texto) =>
        DateOnly.TryParseExact(texto, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : throw Ilegible();
}
