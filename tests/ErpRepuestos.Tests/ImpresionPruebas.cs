using ErpRepuestos.Client.Impresion;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;
using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Contratos.Compras;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Contratos.Tesoreria;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Domain.Ventas;
using SkiaSharp;

namespace ErpRepuestos.Tests;

/// <summary>Datos de la empresa y qué sale impreso en cada comprobante.</summary>
public sealed class ImpresionPruebas(BaseDeDatosDePrueba bd) : PruebasConApi(bd)
{
    private static readonly EmpresaDto Demo = new("Repuestos Demo", "Empresa Demo SRL", "30-71234567-1", IngresosBrutos: "123-4", Direccion: "Calle Falsa 123",
        Localidad: "Ciudad Demo", Provincia: "Córdoba", CodigoPostal: "1234", Telefono: "555-1234", PrefijoCodigo: "DEMO", Pie: "Cambios dentro de los 10 días.");

    private Task<EmpresaDto> GuardarEmpresaAsync(EmpresaDto? datos = null) => EnviarAsync<EmpresaDto>("/configuracion/empresa", datos ?? Demo, put: true);

    private async Task<ParaImprimirDto> VentaAsync(Guid id) => await LeerAsync<ParaImprimirDto>($"/impresion/venta/{id}");

    private static byte[] Logo()
    {
        using var mapa = new SKBitmap(200, 80);
        using (var lienzo = new SKCanvas(mapa))
        {
            lienzo.Clear(SKColors.SteelBlue);
        }

        using var datos = mapa.Encode(SKEncodedImageFormat.Png, 90);
        return datos.ToArray();
    }

    [Fact]
    public async Task Los_datos_de_la_empresa_se_validan_y_hay_una_sola()
    {
        var logo = Logo();
        var guardada = await GuardarEmpresaAsync(Demo with { Logo = logo });
        Assert.Equal(("30712345671", "DEMO"), (guardada.Cuit, guardada.PrefijoCodigo));
        Assert.Equal(logo, guardada.Logo);
        await GuardarEmpresaAsync(Demo with { Logo = logo, Telefono = "555-9999" });
        Assert.Equal("555-9999", (await LeerAsync<EmpresaDto>("/configuracion/empresa")).Telefono);

        await RechazaAsync("/configuracion/empresa", Demo with { Nombre = " " }, "nombre", put: true);
        await RechazaAsync("/configuracion/empresa", Demo with { Cuit = "30-71234567-2" }, "CUIT", put: true);
        await RechazaAsync("/configuracion/empresa", Demo with { Logo = [1, 2, 3, 4, 5] }, "imagen", put: true);

        // La auditoría anota que cambió el logo, sin guardar la imagen.
        var pagina = await Admin.GetStringAsync("/auditoria?entidad=Empresa", Ct);
        Assert.Contains("archivo de", pagina);
        Assert.DoesNotContain(Convert.ToBase64String(logo)[..40], pagina);
    }

    [Fact]
    public async Task La_factura_lleva_el_prefijo_y_avisa_que_no_vale_sin_cae()
    {
        await GuardarEmpresaAsync();
        var articulo = await ArticuloAsync("Leva impresa");
        var cliente = await ClienteAsync("Cliente impreso", "ResponsableInscripto");
        var factura = await ConfirmarAsync(new NuevoComprobanteDto("Factura", cliente.Id, [new(articulo.Id, 2, 1000, 10)], [Efectivo(2178)]));

        var impreso = ArmadorImpresos.Armar(await VentaAsync(factura.Id));
        Assert.Equal(("FACTURA", "A", ArmadorImpresos.NoValido), (impreso.Titulo, impreso.Letra, impreso.Leyenda));
        Assert.Matches(@"^\d{4}-\d{8}$", impreso.Numero);
        var fila = Assert.Single(impreso.Tablas[0].Filas);
        Assert.Equal(["DEMO" + articulo.Codigo, "Leva impresa", "2", "$ 1.000,00", "10", "$ 1.800,00"], fila);
        Assert.Contains(impreso.Totales, t => t is { Titulo: "Neto gravado", Valor: "$ 1.800,00" });
        Assert.Contains(impreso.Totales, t => t is { Titulo: "IVA 21 %", Valor: "$ 378,00" });
        Assert.Contains(impreso.Totales, t => t is { Titulo: "TOTAL", Valor: "$ 2.178,00", Fuerte: true });
        Assert.Contains(impreso.TitularDerecha, d => d.Valor == "20-12345678-6");

        // Un presupuesto no discrimina IVA ni lleva letra de factura.
        var negro = await EnModoAsync("Negro");
        var presupuesto = await ConfirmarAsync(new NuevoComprobanteDto("Factura", cliente.Id, [new(articulo.Id, 1, 1210)], [Efectivo(1210)]), negro);
        var otro = ArmadorImpresos.Armar(await LeerAsync<ParaImprimirDto>($"/impresion/venta/{presupuesto.Id}", negro));
        Assert.Equal(("PRESUPUESTO", "X"), (otro.Titulo, otro.Letra));
        Assert.DoesNotContain(otro.Totales, t => t.Titulo.StartsWith("IVA", StringComparison.Ordinal));

        // Desde blanco no se ve.
        Assert.Equal(System.Net.HttpStatusCode.NotFound, (await Admin.GetAsync($"/impresion/venta/{presupuesto.Id}", Ct)).StatusCode);
    }

    [Fact]
    public async Task La_nota_de_pedido_lleva_ubicacion_sin_prefijo_y_tiene_la_de_pendientes()
    {
        await GuardarEmpresaAsync();
        var articulo = await EnviarAsync<ArticuloDto>("/articulos", new GuardarArticuloDto(null, "Tanque impreso", null, null, null, "Pesos", 1000, 100, null,
            "General", null, null, null, 0, null, Ubicacion: "08E"));
        var cliente = await ClienteAsync("Taller impreso", "Monotributo", cuentaCorriente: true);
        var nota = await ConfirmarAsync(new NuevoComprobanteDto("NotaPedido", cliente.Id, [new(articulo.Id, 5)], []));

        var datos = await VentaAsync(nota.Id);
        Assert.Equal(2, ArmadorImpresos.Plantillas(datos).Count);
        var impreso = ArmadorImpresos.Armar(datos);
        Assert.Equal("Ubic.", impreso.Tablas[0].Columnas[1].Titulo);
        Assert.Equal([articulo.Codigo, "08E", "Tanque impreso", "5"], impreso.Tablas[0].Filas[0][..4]);

        var pendientes = ArmadorImpresos.Armar(datos with { Venta = datos.Venta! with { Items = [datos.Venta.Items[0] with { CantidadFacturada = 3 }] } }, 1);
        Assert.Equal("2", pendientes.Tablas[0].Filas[0][3]);
        var remito = await ConfirmarAsync(new NuevoComprobanteDto("Remito", cliente.Id, [new(articulo.Id, 2)], []));
        var sinPrecios = ArmadorImpresos.Armar(await VentaAsync(remito.Id));
        Assert.Equal(["Código", "Descripción", "Cantidad"], sinPrecios.Tablas[0].Columnas.Select(c => c.Titulo));
        Assert.StartsWith("DEMO", sinPrecios.Tablas[0].Filas[0][0]);
        Assert.NotNull(sinPrecios.Firma);
    }

    [Fact]
    public async Task Se_imprimen_la_orden_de_compra_y_el_recibo()
    {
        await GuardarEmpresaAsync();
        var proveedor = await EnviarAsync<ProveedorDto>("/proveedores", new GuardarProveedorDto(null, "Proveedor impreso", null, null, "ConsumidorFinal"));
        var orden = await EnviarAsync<CompraDto>("/compras/comprobantes", new NuevaCompraDto("OrdenCompra", proveedor.Id, [new(null, "Cubierta", 4, 250)]));
        var datos = await LeerAsync<ParaImprimirDto>($"/impresion/compra/{orden.Id}");
        var impresa = ArmadorImpresos.Armar(datos);
        Assert.Equal(("ORDEN DE COMPRA", null), (impresa.Titulo, impresa.Letra));
        Assert.Equal("$ 1.000,00", impresa.Tablas[0].Filas[0][^1]);
        Assert.Equal(3, ArmadorImpresos.Armar(datos, 1).Tablas[0].Columnas.Count);

        var cliente = await ClienteAsync("Cliente con recibo", "Monotributo", cuentaCorriente: true);
        var recibo = await EnviarAsync<ReciboDto>("/recibos", new NuevoReciboDto(cliente.Id, [], [Efectivo(500)]));
        var papel = ArmadorImpresos.Armar(await LeerAsync<ParaImprimirDto>($"/impresion/recibo/{recibo.Id}"));
        Assert.Equal("RECIBO", papel.Titulo);
        Assert.Contains(new DatoImpreso("Cobrador", "Administrador"), papel.Datos);
        Assert.Equal(["A cuenta", "$ 500,00", ""], papel.Tablas[0].Filas[0]);
        Assert.Equal("Efectivo", papel.Tablas[1].Filas[0][0]);
    }

    [Fact]
    public void Lo_largo_pasa_a_otra_hoja_y_el_pdf_sale_entero()
    {
        var filas = Enumerable.Range(1, 130).Select(i => new[] { $"{i}", i % 10 == 0 ? string.Join(' ', Enumerable.Repeat("Descripción larga", 12)) : "Artículo", "1" }).ToList();
        var impreso = new Impreso(Demo with { Logo = Logo() }, "NOTA DE PEDIDO", "0001-00000001", "X", ArmadorImpresos.NoValido, [new("Fecha", "22/12/2026")], "CLIENTE",
            [new("R. social", "1 - Cliente")], [], [new("DETALLE", [new("Código", 10), new("Descripción", 60), new("Cantidad", 10, true)], filas)],
            [new("TOTAL", "$ 1,00", true)], [string.Join(' ', Enumerable.Repeat("observación", 300))], "Firma", Anulado: true);

        var hojas = DibujanteImpreso.CantidadPaginas(impreso);
        Assert.InRange(hojas, 3, 6);
        Assert.Equal(hojas, DibujanteImpreso.Imagenes(impreso, 72).Count);
        var pdf = DibujanteImpreso.Pdf(impreso);
        Assert.Equal("%PDF"u8.ToArray(), pdf[..4]);
        Assert.Equal(1, DibujanteImpreso.CantidadPaginas(impreso with { Tablas = [impreso.Tablas[0] with { Filas = filas[..5] }], Notas = [] }));
    }

    [Fact]
    public async Task Al_cerrar_un_comprobante_se_abre_la_impresion_y_se_puede_reintentar()
    {
        await GuardarEmpresaAsync();
        var articulo = await ArticuloAsync("Espejo impreso");
        var cliente = await ClienteAsync("Cliente ventana impresa", "Monotributo", cuentaCorriente: true);
        var remito = await ConfirmarAsync(new NuevoComprobanteDto("Remito", cliente.Id, [new(articulo.Id, 1)], []));

        var api = new ClienteApi(Admin);
        var impresora = new ImpresoraFalsa();
        var vm = new ImpresionViewModel(api, impresora, ClaseImpreso.Venta, remito.Id);
        var cerrada = false;
        vm.Cerrada += () => cerrada = true;
        await vm.IniciarAsync();
        Assert.Equal((null, "Mostrador", true), (vm.Aviso, vm.ImpresoraElegida, vm.HayPlantillas));
        Assert.Single(vm.Hojas);
        vm.Copias = 2;

        impresora.Falla = "sin papel";
        await vm.ImprimirAsync();
        Assert.Contains("sin papel", vm.Error);
        Assert.False(cerrada);

        impresora.Falla = null;
        await vm.ImprimirAsync();
        Assert.True(cerrada);
        Assert.Equal([($"REMITO 0001-{remito.Numero:00000000}", "Mostrador", 2)], impresora.Impresos);

        // La ventana la muestra cuando una pantalla la pide.
        var ventana = new VentanaPrincipalViewModel(new Sesion("admin", "Administrador", false, [RolesPredefinidos.Administrador], Permisos.Todos),
            api, api, api, api, apiVentas: api, apiEmpresa: api, impresora: impresora);
        ventana.AbrirCommand.Execute(Titulos.LibroIvaVentas);
        var emitidos = new ComprobantesViewModel(api) { Detalle = remito };
        ventana.Pestanas.Add(emitidos);
        emitidos.Imprimir();
        Assert.NotNull(ventana.Impresion);
        ventana.Impresion.Cerrar();
        Assert.Null(ventana.Impresion);
    }

    private sealed class ImpresoraFalsa : IImpresora
    {
        public string? Falla { get; set; }

        public List<(string Titulo, string Impresora, int Copias)> Impresos { get; } = [];

        public Task<IReadOnlyList<string>> ListarAsync() => Task.FromResult<IReadOnlyList<string>>(["Mostrador", "Oficina"]);

        public Task ImprimirAsync(IDocumentoImprimible impreso, string impresora, int copias)
        {
            if (Falla is not null)
            {
                throw new InvalidOperationException(Falla);
            }

            Impresos.Add((impreso.Nombre, impresora, copias));
            return Task.CompletedTask;
        }

        public void Abrir(string archivo)
        {
        }
    }
}
