using System.Net.Http.Json;
using System.Xml.Linq;
using ErpRepuestos.Client.Impresion;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;
using ErpRepuestos.Contratos.Clientes;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Ventas;
using ErpRepuestos.Infrastructure.Arca;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace ErpRepuestos.Tests;

/// <summary>El CAE, contra un ARCA simulado: qué se manda, qué pasa si lo rechaza y qué pasa si no contesta.</summary>
public sealed class ArcaPruebas(BaseDeDatosDePrueba bd) : PruebasConApi(bd)
{
    private const string Ruta = "/configuracion/arca";
    private const int FacturaA = 1;
    private const int FacturaB = 6;

    // La base se comparte entre las pruebas de la clase, así que ARCA y el punto de venta también.
    private static readonly ArcaSimulado Arca = new();
    private static readonly string Carpeta = Directory.CreateTempSubdirectory("arca").FullName;

    protected override void Configurar(IWebHostBuilder servidor)
    {
        servidor.UseSetting("Erp:Arca:Carpeta", Carpeta);
        servidor.ConfigureTestServices(s => s.AddSingleton<ITransporteArca>(Arca));
        (Arca.Caido, Arca.PierdeLaRespuesta, Arca.CuitInvalido) = (false, false, null);
    }

    private static string Campo(string nombre) => Arca.UltimoDetalle.Elements().First(e => e.Name.LocalName == nombre).Value;

    private static XElement? Bloque(string nombre) => Arca.UltimoDetalle.Elements().FirstOrDefault(e => e.Name.LocalName == nombre);

    private async Task<EstadoArcaDto> ActivarAsync()
    {
        await EnviarAsync<EmpresaDto>("/configuracion/empresa", new EmpresaDto("Prueba", "Prueba SA", ArcaSimulado.Cuit), put: true);
        var (certificado, clave) = ArcaSimulado.Certificado();
        await EnviarAsync<EstadoArcaDto>(Ruta + "/Produccion/certificado", new CargarCertificadoDto(certificado, clave), put: true);
        await EnviarAsync<PruebaArcaDto>(Ruta + "/numeracion", null);
        return await EnviarAsync<EstadoArcaDto>(Ruta + "/activo?valor=true", null, put: true);
    }

    /// <summary>Un servidor recién prendido, que no recuerda que ARCA estaba caído.</summary>
    private async Task ReiniciarAsync()
    {
        await DisposeAsync();
        await InitializeAsync();
    }

    private async Task<ComprobanteDto> FacturarAsync(ClienteDto cliente, Guid articulo, decimal importe) =>
        await ConfirmarAsync(new NuevoComprobanteDto("Factura", cliente.Id, [new(articulo, 1)], [Efectivo(importe)]));

    [Fact]
    public async Task La_factura_sale_con_CAE_y_el_acceso_se_reusa()
    {
        var estado = await ActivarAsync();
        Assert.True(estado.PideCae);
        Assert.Equal("prueba", estado.Produccion!.Titular);
        var articulo = await ArticuloAsync("Bujía con CAE", impuestoInterno: 5);
        await StockAsync(articulo.Id, 10);
        var accesos = Arca.Accesos;

        // 2.000 + 21 % + 5 % de internos.
        var b = await FacturarAsync(await ClienteAsync("Mostrador CAE"), articulo.Id, 2520);
        Assert.Equal((14, false, new DateOnly(2027, 1, 10)), (b.Cae!.Length, b.CaePendiente, b.CaeVencimiento));
        Assert.Equal(("99", "0", "5", "2520.00", "100.00"), (Campo("DocTipo"), Campo("DocNro"), Campo("CondicionIVAReceptorId"), Campo("ImpTotal"), Campo("ImpTrib")));

        var a = await FacturarAsync(await ClienteAsync("Inscripto CAE", "ResponsableInscripto"), articulo.Id, 2520);
        Assert.Equal(("A", "80", "1"), (a.Letra, Campo("DocTipo"), Campo("CondicionIVAReceptorId")));

        // Desde 2021 el monotributista recibe A: con B, ARCA lo rechaza.
        var monotributo = await FacturarAsync(await ClienteAsync("Monotributo CAE", "Monotributo"), articulo.Id, 2520);
        Assert.Equal(("A", "6"), (monotributo.Letra, Campo("CondicionIVAReceptorId")));
        Assert.True(monotributo.Cae is not null);
        Assert.Equal(accesos, Arca.Accesos);
        Assert.All(Arca.Urls, u => Assert.DoesNotContain("homo", u));
    }

    [Fact]
    public async Task Las_notas_van_en_positivo_y_dicen_que_corrigen()
    {
        await ActivarAsync();
        var articulo = await ArticuloAsync("Cubierta con nota");
        await StockAsync(articulo.Id, 10);
        var cliente = await ClienteAsync("Cliente nota CAE");
        var factura = await FacturarAsync(cliente, articulo.Id, 2420);

        var nota = await ConfirmarAsync(new NuevoComprobanteDto("NotaCredito", cliente.Id, [new(articulo.Id, -1)], [Efectivo(-2420)], ComprobanteAsociadoId: factura.Id));
        Assert.NotNull(nota.Cae);
        Assert.Equal(-2420m, nota.Total);
        Assert.Equal("2420.00", Campo("ImpTotal"));
        Assert.Contains(Bloque("CbtesAsoc")!.Descendants(), e => e.Name.LocalName == "Nro" && e.Value == $"{factura.Numero}");

        var suelta = await ConfirmarAsync(new NuevoComprobanteDto("NotaCredito", cliente.Id, [new(articulo.Id, -1)], [Efectivo(-2420)]));
        Assert.NotNull(suelta.Cae);
        Assert.NotNull(Bloque("PeriodoAsoc"));
        Assert.Null(Bloque("CbtesAsoc"));
    }

    [Fact]
    public async Task Si_ARCA_lo_rechaza_no_se_graba_nada_y_el_numero_queda_libre()
    {
        await ActivarAsync();
        var articulo = await ArticuloAsync("Espejo rechazado");
        await StockAsync(articulo.Id, 10);
        var cliente = await ClienteAsync("Inscripto rechazado", "ResponsableInscripto");
        var pedido = new NuevoComprobanteDto("Factura", cliente.Id, [new(articulo.Id, 1)], [Efectivo(2420)]);
        var antes = Arca.Ultimo(FacturaA, 1);
        Arca.CuitInvalido = "20123456786";
        await RechazaAsync("/comprobantes", pedido, "10015");
        Arca.CuitInvalido = null;
        Assert.Equal(10m, (await LeerAsync<ArticuloVentaDto>($"/ventas/articulos/codigo/{articulo.Codigo}?clienteId={cliente.Id}")).Stock);
        Assert.Equal(antes + 1, (await ConfirmarAsync(pedido)).Numero);
    }

    [Fact]
    public async Task Si_ARCA_no_contesta_se_vende_igual_y_el_CAE_llega_despues_en_orden()
    {
        await ActivarAsync();
        var articulo = await ArticuloAsync("Cadena sin conexión");
        await StockAsync(articulo.Id, 10);
        var cliente = await ClienteAsync("Cliente sin conexión");
        Arca.Caido = true;
        var primera = await FacturarAsync(cliente, articulo.Id, 2420);
        var segunda = await FacturarAsync(cliente, articulo.Id, 2420);
        Assert.Equal((true, true, null), (primera.CaePendiente, segunda.CaePendiente, primera.Cae));
        await RechazaAsync("/comprobantes", new NuevoComprobanteDto("NotaCredito", cliente.Id, [new(articulo.Id, -1)], [Efectivo(-2420)], ComprobanteAsociadoId: primera.Id),
            "espera el CAE");
        Assert.Equal(2, (await LeerAsync<EstadoArcaDto>(Ruta)).Pendientes.Count);
        Assert.Contains(await LeerAsync<List<AvisoInicioDto>>("/inicio"), a => a is { Clave: "SinCae", Cantidad: 2 });
        await RechazaAsync(Ruta + "/activo?valor=false", null, "esperan el CAE", put: true);

        // Vuelve ARCA; se saltea la pausa de un minuto que evita esperarlo en cada factura.
        Arca.Caido = false;
        await ReiniciarAsync();
        Assert.Empty((await EnviarAsync<EstadoArcaDto>(Ruta + "/pendientes", null)).Pendientes);
        Assert.NotNull((await LeerAsync<ComprobanteDto>($"/comprobantes/{segunda.Id}")).Cae);
        Assert.Equal(segunda.Numero, Arca.Ultimo(FacturaB, 1));
    }

    [Fact]
    public async Task Si_se_pierde_la_respuesta_se_recupera_el_mismo_CAE_sin_facturar_dos_veces()
    {
        await ActivarAsync();
        var articulo = await ArticuloAsync("Filtro perdido");
        await StockAsync(articulo.Id, 10);
        var cliente = await ClienteAsync("Cliente perdido");
        Arca.PierdeLaRespuesta = true;
        var factura = await FacturarAsync(cliente, articulo.Id, 2420);
        Assert.True(factura.CaePendiente);
        Assert.Equal(factura.Numero, Arca.Ultimo(FacturaB, 1)); // ARCA sí la autorizó

        Arca.PierdeLaRespuesta = false;
        await ReiniciarAsync();
        await EnviarAsync<EstadoArcaDto>(Ruta + "/pendientes", null);
        Assert.NotNull((await LeerAsync<ComprobanteDto>($"/comprobantes/{factura.Id}")).Cae);
        Assert.Equal(factura.Numero, Arca.Ultimo(FacturaB, 1));
    }

    [Fact]
    public async Task Si_se_facturo_desde_otro_sistema_avisa_y_se_corrige_la_numeracion()
    {
        await ActivarAsync();
        var articulo = await ArticuloAsync("Amortiguador numerado");
        await StockAsync(articulo.Id, 10);
        var cliente = await ClienteAsync("Cliente numerado");
        var otro = Arca.Ultimo(FacturaB, 1) + 1;
        Arca.Ocupar(FacturaB, 1, otro);
        var pedido = new NuevoComprobanteDto("Factura", cliente.Id, [new(articulo.Id, 1)], [Efectivo(2420)]);
        await RechazaAsync("/comprobantes", pedido, "usado en ARCA por otro comprobante");

        var prueba = await EnviarAsync<PruebaArcaDto>(Ruta + "/Produccion/probar", null);
        Assert.False(prueba.Numeraciones.Single(n => n is { Tipo: "Factura", Letra: "B" }).Coincide);
        Assert.All((await EnviarAsync<PruebaArcaDto>(Ruta + "/numeracion", null)).Numeraciones, n => Assert.True(n.Coincide));
        Assert.Equal(otro + 1, (await ConfirmarAsync(pedido)).Numero);
    }

    [Fact]
    public async Task El_certificado_se_controla_y_la_clave_no_sale_nunca()
    {
        await ActivarAsync();
        const string ruta = Ruta + "/Homologacion/certificado";
        var (certificado, clave) = ArcaSimulado.Certificado();
        await RechazaAsync(ruta, new CargarCertificadoDto(certificado), "Falta la clave privada", put: true);
        await RechazaAsync(ruta, new CargarCertificadoDto(certificado, ArcaSimulado.Certificado().Clave), "no es la de ese certificado", put: true);
        await RechazaAsync(ruta, new CargarCertificadoDto([1, 2, 3], clave), "No se pudo leer", put: true);
        var ajeno = ArcaSimulado.Certificado("20999999993");
        await RechazaAsync(ruta, new CargarCertificadoDto(ajeno.Certificado, ajeno.Clave), "es del CUIT 20999999993", put: true);
        var vencido = ArcaSimulado.Certificado(diasQueVale: -1);
        await RechazaAsync(ruta, new CargarCertificadoDto(vencido.Certificado, vencido.Clave), "venci", put: true);

        using var paraPfx = System.Security.Cryptography.X509Certificates.X509Certificate2.CreateFromPem(
            System.Text.Encoding.ASCII.GetString(certificado), System.Text.Encoding.ASCII.GetString(clave));
        var pfx = paraPfx.Export(System.Security.Cryptography.X509Certificates.X509ContentType.Pfx, "secreta");
        await RechazaAsync(ruta, new CargarCertificadoDto(pfx, null, "otra"), "No se pudo leer", put: true);
        Assert.NotNull((await EnviarAsync<EstadoArcaDto>(ruta, new CargarCertificadoDto(pfx, null, "secreta"), put: true)).Homologacion!.Vence);

        Assert.StartsWith("El ARCA de pruebas autoriz", (await EnviarAsync<PruebaArcaDto>(Ruta + "/prueba", null)).Mensaje);
        Assert.Contains(Arca.Urls, u => u.Contains("homo", StringComparison.Ordinal));
        Arca.Urls.Clear();
        Assert.DoesNotContain("PRIVATE", await Admin.GetStringAsync(Ruta, Ct));
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(Path.Combine(Carpeta, "produccion.pem")));
        }

        (await Admin.DeleteAsync(ruta, Ct)).EnsureSuccessStatusCode();
        Assert.Null((await LeerAsync<EstadoArcaDto>(Ruta)).Homologacion);
        Assert.Contains("desactiv", await (await Admin.DeleteAsync(Ruta + "/Produccion/certificado", Ct)).Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task El_pedido_de_certificado_deja_la_clave_en_el_servidor()
    {
        await ActivarAsync();
        var pedido = await EnviarAsync<PedidoCertificadoDto>(Ruta + "/Homologacion/pedido", null);
        Assert.StartsWith("-----BEGIN CERTIFICATE REQUEST-----", pedido.Texto);
        Assert.DoesNotContain("PRIVATE", pedido.Texto);
        Assert.Null((await LeerAsync<EstadoArcaDto>(Ruta)).Homologacion!.Vence);

        // ARCA firma el pedido y devuelve el certificado: se carga solo, sin .key.
        using var ca = System.Security.Cryptography.RSA.Create(2048);
        var leido = System.Security.Cryptography.X509Certificates.CertificateRequest.LoadSigningRequestPem(
            pedido.Texto, System.Security.Cryptography.HashAlgorithmName.SHA256, signerSignaturePadding: System.Security.Cryptography.RSASignaturePadding.Pkcs1);
        Assert.Contains(ArcaSimulado.Cuit, leido.SubjectName.Name);
        using var certificado = leido.Create(new System.Security.Cryptography.X509Certificates.X500DistinguishedName("CN=Computadores Test"),
            System.Security.Cryptography.X509Certificates.X509SignatureGenerator.CreateForRSA(ca, System.Security.Cryptography.RSASignaturePadding.Pkcs1),
            DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddYears(2), [1, 2, 3]);
        var estado = await EnviarAsync<EstadoArcaDto>(Ruta + "/Homologacion/certificado",
            new CargarCertificadoDto(System.Text.Encoding.ASCII.GetBytes(certificado.ExportCertificatePem())), put: true);
        Assert.Equal("erp-repuestos", estado.Homologacion!.Titular);
        Assert.NotNull(estado.Homologacion.Vence);
        (await Admin.DeleteAsync(Ruta + "/Homologacion/certificado", Ct)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Si_el_cliente_cambia_de_condicion_la_nota_sigue_a_su_factura_y_el_pedido_a_la_nueva()
    {
        await ActivarAsync();
        var articulo = await ArticuloAsync("Piñón con cambio");
        await StockAsync(articulo.Id, 10);
        var cliente = await ClienteAsync("Cliente que se inscribe", "Exento", cuentaCorriente: true);
        var factura = await FacturarAsync(cliente, articulo.Id, 2420);
        await ConfirmarAsync(new NuevoComprobanteDto("NotaPedido", cliente.Id, [new(articulo.Id, 1)], []));
        await EnviarAsync<ClienteDto>($"/clientes/{cliente.Id}", new GuardarClienteDto(null, cliente.RazonSocial, null, "20123456786", "ResponsableInscripto",
            null, null, null, null, null, null, "Publico", 0, 0, true, null, null), put: true);

        var nota = await ConfirmarAsync(new NuevoComprobanteDto("NotaCredito", cliente.Id, [new(articulo.Id, -1)], [Efectivo(-2420)], ComprobanteAsociadoId: factura.Id));
        Assert.Equal(("B", "4", "80"), (nota.Letra, Campo("CondicionIVAReceptorId"), Campo("DocTipo")));
        Assert.NotNull(nota.Cae);

        // El pedido se hizo a $ 2.420 con IVA: en la factura A va el neto.
        var pedidos = await LeerAsync<List<PendienteFacturarDto>>($"/comprobantes/pendientes?clienteId={cliente.Id}");
        Assert.All(pedidos.SelectMany(p => p.Items), i => Assert.Equal(2000m, i.PrecioUnitario));
    }

    [Fact]
    public async Task La_impresa_lleva_CAE_QR_codigo_y_las_leyendas_de_cada_letra()
    {
        await ActivarAsync();
        var articulo = await ArticuloAsync("Casco impreso con CAE");
        await StockAsync(articulo.Id, 10);
        var factura = await FacturarAsync(await ClienteAsync("Mostrador impreso"), articulo.Id, 2420);
        var b = ArmadorImpresos.Armar(await LeerAsync<ParaImprimirDto>($"/impresion/venta/{factura.Id}"));
        Assert.Null(b.Leyenda);
        Assert.Equal("06", b.Autorizacion!.CodigoTipo);
        Assert.Contains($"CAE N.º: {factura.Cae}", b.Autorizacion.Renglones);
        Assert.Contains("IVA Contenido: $ 420,00", b.Notas);

        const string prefijo = "https://www.arca.gob.ar/fe/qr/?p=";
        Assert.StartsWith(prefijo, b.Autorizacion.Qr);
        using var qr = System.Text.Json.JsonDocument.Parse(Convert.FromBase64String(b.Autorizacion.Qr[prefijo.Length..]));
        var datos = qr.RootElement;
        Assert.Equal((factura.Numero, 2420m, 99, 0L, long.Parse(factura.Cae!, System.Globalization.CultureInfo.InvariantCulture)),
            (datos.GetProperty("nroCmp").GetInt64(), datos.GetProperty("importe").GetDecimal(), datos.GetProperty("tipoDocRec").GetInt32(),
                datos.GetProperty("nroDocRec").GetInt64(), datos.GetProperty("codAut").GetInt64()));
        Assert.NotEmpty(b.Pdf());

        var a = ArmadorImpresos.Armar(await LeerAsync<ParaImprimirDto>(
            $"/impresion/venta/{(await FacturarAsync(await ClienteAsync("Monotributo impreso", "Monotributo"), articulo.Id, 2420)).Id}"));
        Assert.Contains(a.Notas, n => n.Contains("27.618", StringComparison.Ordinal));
        Assert.DoesNotContain(a.Notas, n => n.StartsWith("IVA Contenido", StringComparison.Ordinal));
    }

    [Fact]
    public async Task La_pantalla_carga_el_certificado_prueba_y_activa()
    {
        await ActivarAsync();
        await EnviarAsync<EstadoArcaDto>(Ruta + "/activo?valor=false", null, put: true);
        var vm = new ArcaViewModel(new ClienteApi(Admin));
        await vm.IniciarAsync();
        Assert.True(vm.PuedeActivar);
        Assert.StartsWith("Certificado \"prueba\"", vm.TextoCertificado);

        vm.Ambiente = vm.Ambientes[1];
        Assert.Equal("No hay ningún certificado cargado.", vm.TextoCertificado);
        Assert.False(vm.CargarCommand.CanExecute(null));
        var (certificado, clave) = ArcaSimulado.Certificado();
        vm.Certificado = ("prueba.crt", certificado);
        await vm.CargarCommand.ExecuteAsync(null);
        Assert.Contains("Falta la clave privada", vm.Error);
        vm.Clave = ("prueba.key", clave);
        await vm.CargarCommand.ExecuteAsync(null);
        Assert.Null(vm.Error);
        await vm.FacturaDePruebaCommand.ExecuteAsync(null);
        Assert.Contains("No es real", vm.Mensaje);
        (await Admin.DeleteAsync(Ruta + "/Homologacion/certificado", Ct)).EnsureSuccessStatusCode();
        Arca.Urls.Clear();

        vm.Ambiente = vm.Ambientes[0];
        Arca.Ocupar(FacturaA, 1, Arca.Ultimo(FacturaA, 1) + 1);
        await vm.ProbarCommand.ExecuteAsync(null);
        Assert.Contains("la numeración no coincide", vm.Error);
        await vm.ActivarCommand.ExecuteAsync(null);
        Assert.False(vm.Pide);
        await vm.SeguirNumeracionCommand.ExecuteAsync(null);
        Assert.Null(vm.Error);
        await vm.ActivarCommand.ExecuteAsync(null);
        Assert.True(vm.Pide);
    }

    /// <summary>Con las dos alícuotas, el neto se reparte de forma que cada IVA cierre: se prueba con muchos importes.</summary>
    [Fact]
    public void El_neto_se_reparte_entre_las_dos_alicuotas()
    {
        var azar = new Random(7);
        for (var i = 0; i < 20_000; i++)
        {
            var conIva = i % 2 == 0;
            decimal Importe() => azar.Next(1, 90_000_000) / 100m;
            var t = CalculadoraComprobante.Calcular(conIva,
                [new(1, Importe(), 0, Domain.Articulos.AlicuotaIva.General), new(1, Importe(), 0, Domain.Articulos.AlicuotaIva.Reducida)], 0);
            var alicuotas = ServicioArca.Alicuotas(t.Neto, t.Iva21, t.Iva105);
            Assert.Equal(t.Neto, alicuotas.Sum(a => a.Base));
            Assert.All(alicuotas, a => Assert.InRange((a.Base * (a.Id == 5 ? 0.21m : 0.105m)) - a.Importe, -0.01m, 0.01m));
        }
    }
}
