using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Contratos.Clientes;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Contratos.Inventario;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Domain.Ventas;

namespace ErpRepuestos.Tests;

public sealed class VentasPruebas(BaseDeDatosDePrueba bd) : IClassFixture<BaseDeDatosDePrueba>, IAsyncLifetime
{
    private ApiDePrueba api = null!;
    private HttpClient admin = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        api = new ApiDePrueba(bd.CadenaConexion);
        admin = await api.ComoAdminAsync();
    }

    public async ValueTask DisposeAsync() => await api.DisposeAsync();

    // ---------- Cálculo ----------

    [Fact]
    public void Factura_B_saca_el_IVA_de_adentro_y_el_total_es_lo_que_se_ve()
    {
        var t = CalculadoraComprobante.Calcular(true,
        [
            new RenglonACalcular(2, 1000, 0, AlicuotaIva.General),
            new RenglonACalcular(1, 3000, 10, AlicuotaIva.General),
        ], 0);

        Assert.Equal(4700m, t.Total);
        Assert.Equal(3884.30m, t.Neto);
        Assert.Equal(815.70m, t.Iva21);
        Assert.Equal(4700m, t.Neto + t.Iva21);
    }

    [Fact]
    public void Factura_A_suma_el_IVA_por_alicuota_y_aplica_el_descuento_general()
    {
        var t = CalculadoraComprobante.Calcular(false,
        [
            new RenglonACalcular(1, 1000, 0, AlicuotaIva.General),
            new RenglonACalcular(1, 1000, 0, AlicuotaIva.Reducida),
            new RenglonACalcular(1, 500, 0, AlicuotaIva.Exento),
        ], 10);

        Assert.Equal((1800m, 189m, 94.5m, 450m), (t.Neto, t.Iva21, t.Iva105, t.Exento));
        Assert.Equal(2533.5m, t.Total);
        Assert.Equal(250m, t.Descuento);
    }

    [Theory]
    [InlineData(1000, 1000, 10, 0, 10)]
    [InlineData(1000, 900, 0, 0, 10)] // precio pisado a mano
    [InlineData(1000, 1000, 10, 10, 19)]
    [InlineData(1000, 1100, 0, 0, -10)]
    public void El_descuento_efectivo_suma_precio_bonificacion_y_descuento(decimal lista, decimal precio, decimal bonif, decimal desc, decimal esperado) =>
        Assert.Equal(esperado, CalculadoraComprobante.DescuentoEfectivo(lista, precio, bonif, desc));

    // ---------- Facturas ----------

    [Fact]
    public async Task Factura_B_toma_el_precio_de_la_lista_del_cliente_numera_y_descuenta_stock()
    {
        var articulo = await ArticuloAsync("Cubierta 90/90-18", costo: 1000, publico: 100);
        await StockAsync(articulo.Id, 10);
        var cliente = await ClienteAsync("Consumidor de prueba", "ConsumidorFinal", "Publico");

        var lista = await ArticuloVentaAsync(articulo.Codigo, cliente.Id);
        Assert.Equal((2000m, 2420m, 10m), (lista.PrecioNeto, lista.PrecioConIva, lista.Stock));

        var primera = await ConfirmarAsync(new NuevoComprobanteDto("Factura", cliente.Id, [new(articulo.Id, 2)], [Efectivo(4840)]));
        var segunda = await ConfirmarAsync(new NuevoComprobanteDto("Factura", cliente.Id, [new(articulo.Id, 1, 2000)], [Efectivo(2000)]));

        Assert.Equal(("Factura", "B", true), (primera.Nombre, primera.Letra, primera.PreciosConIva));
        Assert.Equal((4840m, 4000m, 840m), (primera.Total, primera.Neto, primera.Iva21));
        Assert.Equal(2420m, primera.Items[0].PrecioUnitario);
        Assert.Equal(primera.Numero + 1, segunda.Numero);
        Assert.StartsWith("FB 0001-", primera.NumeroCompleto);
        Assert.Equal(2000m, segunda.Total);

        Assert.Equal(7m, (await ArticuloVentaAsync(articulo.Codigo, cliente.Id)).Stock);
        var movimientos = await admin.GetFromJsonAsync<List<MovimientoStockDto>>($"/stock/articulo/{articulo.Id}/movimientos", Ct);
        Assert.Equal(("Egreso", "Venta", -1m), (movimientos![0].Tipo, movimientos[0].Motivo, movimientos[0].Cantidad));

        var leida = await admin.GetFromJsonAsync<ComprobanteDto>($"/comprobantes/{primera.Id}", Ct);
        Assert.Equal((primera.Total, 4840m), (leida!.Total, leida.Subtotal));
    }

    [Fact]
    public async Task Factura_A_al_inscripto_va_sin_IVA_y_lo_suma_con_la_lista_y_el_ajuste_del_cliente()
    {
        var articulo = await ArticuloAsync("Kit de embrague", costo: 1000, publico: 100, mayorista: 50);
        var cliente = await ClienteAsync("Repuestera inscripta", "ResponsableInscripto", "Mayorista", descuento: 10);

        var factura = await ConfirmarAsync(new NuevoComprobanteDto("Factura", cliente.Id, [new(articulo.Id, 1)], [Efectivo(1633.5m)]));

        Assert.Equal(("A", false), (factura.Letra, factura.PreciosConIva));
        Assert.Equal(1350m, factura.Items[0].PrecioUnitario); // 1500 de mayorista − 10 % del cliente
        Assert.Equal((1350m, 283.5m, 1633.5m), (factura.Neto, factura.Iva21, factura.Total));
        Assert.StartsWith("FA ", factura.NumeroCompleto);
    }

    [Fact]
    public async Task El_cobro_tiene_que_dar_el_total_y_la_tarjeta_lleva_cupon()
    {
        var articulo = await ArticuloAsync("Bujía de cobro", costo: 500, publico: 100);
        var cliente = await ClienteAsync("Cobro de prueba", "ConsumidorFinal", "Publico");
        NuevoComprobanteDto Pedido(params NuevoPagoDto[] pagos) => new("Factura", cliente.Id, [new(articulo.Id, 1)], pagos);

        var falta = await admin.PostAsJsonAsync("/comprobantes", Pedido(Efectivo(1000)), Ct);
        var sinCupon = await admin.PostAsJsonAsync("/comprobantes", Pedido(new NuevoPagoDto("Tarjeta", 1210, "Mercado Pago débito")), Ct);
        var sinCtaCte = await admin.PostAsJsonAsync("/comprobantes", Pedido(new NuevoPagoDto("CuentaCorriente", 1210)), Ct);

        Assert.Contains("no coincide con el total", await falta.Content.ReadAsStringAsync(Ct));
        Assert.Contains("cupón", await sinCupon.Content.ReadAsStringAsync(Ct));
        Assert.Contains("no tiene cuenta corriente", await sinCtaCte.Content.ReadAsStringAsync(Ct));

        var combinado = await ConfirmarAsync(Pedido(
            Efectivo(200),
            new NuevoPagoDto("Dolares", 0, MontoDolares: 0.5m, Cotizacion: 1000),
            new NuevoPagoDto("Tarjeta", 510, "Mercado Pago crédito", "000123", Cuotas: 3)));
        Assert.Equal(3, combinado.Pagos.Count);
        Assert.Equal(500m, combinado.Pagos[1].Importe);
        Assert.Equal(0m, combinado.ImporteCuentaCorriente);
    }

    [Fact]
    public async Task La_cuenta_corriente_respeta_el_limite_de_credito()
    {
        var articulo = await ArticuloAsync("Cadena cta cte", costo: 1000, publico: 0, mayorista: 0);
        var cliente = await ClienteAsync("Taller con cuenta", "Monotributo", "Mayorista", cuentaCorriente: true, limite: 2000);

        var primera = await ConfirmarAsync(new NuevoComprobanteDto("Factura", cliente.Id, [new(articulo.Id, 1)], [new NuevoPagoDto("CuentaCorriente", 1210)]));
        var excede = await admin.PostAsJsonAsync("/comprobantes",
            new NuevoComprobanteDto("Factura", cliente.Id, [new(articulo.Id, 1)], [new NuevoPagoDto("CuentaCorriente", 1210)]), Ct);

        Assert.Equal(1210m, primera.ImporteCuentaCorriente);
        Assert.Contains("límite de crédito", await excede.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task El_descuento_no_puede_pasar_el_tope_del_articulo_para_la_lista()
    {
        var articulo = await ArticuloAsync("Pastillas con tope", costo: 1000, publico: 100, topeMayorista: 10);
        var cliente = await ClienteAsync("Mayorista con tope", "ConsumidorFinal", "Mayorista");
        // Mayorista sin margen propio ni tramos: 1000 + IVA = 1210.

        var bonificado = await admin.PostAsJsonAsync("/comprobantes",
            new NuevoComprobanteDto("Factura", cliente.Id, [new(articulo.Id, 1, Bonificacion: 15)], [Efectivo(1028.5m)]), Ct);
        var pisado = await admin.PostAsJsonAsync("/comprobantes",
            new NuevoComprobanteDto("Factura", cliente.Id, [new(articulo.Id, 1, 1000)], [Efectivo(1000)]), Ct);
        var permitido = await admin.PostAsJsonAsync("/comprobantes",
            new NuevoComprobanteDto("Factura", cliente.Id, [new(articulo.Id, 1, 1100)], [Efectivo(1100)]), Ct);

        Assert.Contains("máximo permitido es 10 %", await bonificado.Content.ReadAsStringAsync(Ct));
        Assert.Equal(HttpStatusCode.BadRequest, pisado.StatusCode);
        Assert.Equal(HttpStatusCode.Created, permitido.StatusCode);
    }

    [Fact]
    public async Task No_vende_sin_stock_si_el_articulo_no_lo_permite()
    {
        var articulo = await ArticuloAsync("Sin stock negativo", costo: 100, publico: 0, permiteNegativo: false);
        var cliente = await ClienteAsync("Cliente stock", "ConsumidorFinal", "Publico");

        var respuesta = await admin.PostAsJsonAsync("/comprobantes",
            new NuevoComprobanteDto("Factura", cliente.Id, [new(articulo.Id, 1)], [Efectivo(121)]), Ct);

        Assert.Contains("no permite stock negativo", await respuesta.Content.ReadAsStringAsync(Ct));
        Assert.Equal(0m, (await ArticuloVentaAsync(articulo.Codigo, cliente.Id)).Stock);
    }

    [Fact]
    public async Task La_nota_de_credito_va_en_negativo_y_devuelve_el_stock()
    {
        var articulo = await ArticuloAsync("Casco devuelto", costo: 1000, publico: 0);
        await StockAsync(articulo.Id, 5);
        var cliente = await ClienteAsync("Cliente devolución", "ConsumidorFinal", "Publico");
        var factura = await ConfirmarAsync(new NuevoComprobanteDto("Factura", cliente.Id, [new(articulo.Id, 2)],
            [new NuevoPagoDto("Tarjeta", 2420, "Mercado Pago débito", "7788")]));

        var positivo = await admin.PostAsJsonAsync("/comprobantes",
            new NuevoComprobanteDto("NotaCredito", cliente.Id, [new(articulo.Id, 1)], [Efectivo(1210)]), Ct);
        Assert.Contains("en negativo", await positivo.Content.ReadAsStringAsync(Ct));

        var sinCupon = await admin.PostAsJsonAsync("/comprobantes",
            new NuevoComprobanteDto("NotaCredito", cliente.Id, [new(articulo.Id, -1)], [new NuevoPagoDto("Tarjeta", -1210, "Mercado Pago débito")]), Ct);
        Assert.Contains("cupón de la venta original", await sinCupon.Content.ReadAsStringAsync(Ct));

        var nota = await ConfirmarAsync(new NuevoComprobanteDto("NotaCredito", cliente.Id, [new(articulo.Id, -1)],
            [new NuevoPagoDto("Tarjeta", -1210, "Mercado Pago débito", "7788")], ComprobanteAsociadoId: factura.Id));

        Assert.Equal(("Nota de crédito", -1210m, factura.Id), (nota.Nombre, nota.Total, nota.ComprobanteAsociadoId));
        Assert.StartsWith("NCB ", nota.NumeroCompleto);
        Assert.Equal(4m, (await ArticuloVentaAsync(articulo.Codigo, cliente.Id)).Stock);
    }

    // ---------- Modos (Ctrl+2) ----------

    [Fact]
    public async Task En_negro_se_hacen_presupuestos_con_su_numeracion_y_cada_modo_ve_lo_suyo()
    {
        var sinClave = await admin.PostAsJsonAsync("/auth/modo", new CambioModoDto("Negro", "lo-que-sea"), Ct);
        Assert.Contains("Todavía no se cargó la clave", await sinClave.Content.ReadAsStringAsync(Ct));

        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync("/configuracion/claves-modo", new ClavesModoDto("clave-negra", "clave-gris"), Ct)).StatusCode);
        Assert.Equal(new EstadoClavesModoDto(true, true), await admin.GetFromJsonAsync<EstadoClavesModoDto>("/configuracion/claves-modo", Ct));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/auth/modo", new CambioModoDto("Negro", "otra"), Ct)).StatusCode);

        var articulo = await ArticuloAsync("Espejo presupuesto", costo: 1000, publico: 0);
        var cliente = await ClienteAsync("Cliente presupuesto", "ResponsableInscripto", "Publico");

        var negro = await EnModoAsync("Negro", "clave-negra");
        var sesion = await negro.GetFromJsonAsync<SesionModo>("/auth/yo", Ct);
        Assert.Equal("Negro", sesion!.Modo);
        var respuesta = await negro.PostAsJsonAsync("/comprobantes",
            new NuevoComprobanteDto("Factura", cliente.Id, [new(articulo.Id, 1)], [Efectivo(1210)]), Ct);
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var presupuesto = (await respuesta.Content.ReadFromJsonAsync<ComprobanteDto>(Ct))!;

        // Aunque el cliente es inscripto, el presupuesto va con IVA incluido y su propio punto de venta.
        Assert.Equal(("Negro", "Presupuesto", true, 2, 1L), (presupuesto.Circuito, presupuesto.Nombre, presupuesto.PreciosConIva, presupuesto.PuntoVenta, presupuesto.Numero));
        Assert.Equal(1210m, presupuesto.Total);

        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/comprobantes/{presupuesto.Id}", Ct)).StatusCode);
        Assert.DoesNotContain(presupuesto.Id, (await admin.GetFromJsonAsync<PaginaDto<ComprobanteResumenDto>>($"/comprobantes?clienteId={cliente.Id}", Ct))!.Items.Select(c => c.Id));

        var gris = await EnModoAsync("Gris", "clave-gris");
        Assert.Equal(HttpStatusCode.OK, (await gris.GetAsync($"/comprobantes/{presupuesto.Id}", Ct)).StatusCode);
        var enGris = await gris.PostAsJsonAsync("/comprobantes",
            new NuevoComprobanteDto("Factura", cliente.Id, [new(articulo.Id, 1)], [Efectivo(1210)]), Ct);
        Assert.Contains("modo gris", await enGris.Content.ReadAsStringAsync(Ct));

        // Las notas de pedido van solo en blanco.
        var pedido = await negro.PostAsJsonAsync("/comprobantes", new NuevoComprobanteDto("NotaPedido", cliente.Id, [new(articulo.Id, 1)], []), Ct);
        Assert.Contains("se hacen en modo blanco", await pedido.Content.ReadAsStringAsync(Ct));

        // Cambiar la contraseña no saca del modo.
        foreach (var (actual, nueva) in new[] { (ApiDePrueba.ClaveAdmin, "Transitoria1"), ("Transitoria1", ApiDePrueba.ClaveAdmin) })
        {
            var cambio = await negro.PostAsJsonAsync("/auth/cambiar-clave", new { claveActual = actual, claveNueva = nueva }, Ct);
            Assert.Equal(HttpStatusCode.OK, cambio.StatusCode);
            var token = (await cambio.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>(Ct)).GetProperty("accessToken").GetString();
            negro.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
            Assert.Equal("Negro", (await negro.GetFromJsonAsync<SesionModo>("/auth/yo", Ct))!.Modo);
        }

        // Volver a blanco no pide clave.
        Assert.Equal(HttpStatusCode.OK, (await negro.PostAsJsonAsync("/auth/modo", new CambioModoDto("Blanco", null), Ct)).StatusCode);
    }

    [Fact]
    public async Task La_busqueda_de_articulos_va_por_palabras_sueltas_y_acepta_porcentaje()
    {
        var cliente = await ClienteAsync("Cliente búsqueda", "ConsumidorFinal", "Publico");
        await ArticuloAsync("CAMARA 225/250X16 PRUEBA", costo: 10, publico: 0);
        await ArticuloAsync("CAMARA 300X17 PRUEBA", costo: 10, publico: 0);
        await ArticuloAsync("CUBIERTA CAMARA 250 PRUEBA", costo: 10, publico: 0);

        var palabras = await BuscarAsync("250 cam", cliente.Id);
        var comodin = await BuscarAsync("%CAM%250", cliente.Id);
        var empiezaPrimero = await BuscarAsync("camara prueba", cliente.Id);

        Assert.Equal(["CAMARA 225/250X16 PRUEBA", "CUBIERTA CAMARA 250 PRUEBA"], palabras);
        Assert.Equal(["CAMARA 225/250X16 PRUEBA", "CUBIERTA CAMARA 250 PRUEBA"], comodin);
        Assert.Equal(["CAMARA 225/250X16 PRUEBA", "CAMARA 300X17 PRUEBA", "CUBIERTA CAMARA 250 PRUEBA"], empiezaPrimero);
    }

    // ---------- Nota de pedido y remito ----------

    [Fact]
    public async Task La_nota_de_pedido_es_solo_para_clientes_con_cuenta_corriente()
    {
        var articulo = await ArticuloAsync("Corona pedido prueba", costo: 1000, publico: 100);
        var consumidor = await ClienteAsync("Consumidor sin pedido", "ConsumidorFinal", "Publico");

        var respuesta = await admin.PostAsJsonAsync("/comprobantes",
            new NuevoComprobanteDto("NotaPedido", consumidor.Id, [new(articulo.Id, 1)], []), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        Assert.Contains("cuenta corriente", await respuesta.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task La_factura_en_dolares_guarda_la_cotizacion_y_los_importes_en_pesos()
    {
        var articulo = await ArticuloAsync("Faro dolar prueba", costo: 1000, publico: 100); // $ 2.420 con IVA
        var cliente = await ClienteAsync("Cliente en dolares", "ConsumidorFinal", "Publico");

        var sinCotizacion = await admin.PostAsJsonAsync("/comprobantes",
            new NuevoComprobanteDto("Factura", cliente.Id, [new(articulo.Id, 1)], [Efectivo(2420)], Moneda: "Dolares"), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, sinCotizacion.StatusCode);

        var factura = await ConfirmarAsync(
            new NuevoComprobanteDto("Factura", cliente.Id, [new(articulo.Id, 1)], [Efectivo(2420)], Moneda: "Dolares", Cotizacion: 1210));
        Assert.Equal(("Dolares", 1210m, 2420m), (factura.Moneda, factura.Cotizacion, factura.Total));
    }

    [Fact]
    public async Task La_nota_de_pedido_no_cobra_ni_mueve_stock_compromete_y_se_factura_en_partes()
    {
        var articulo = await ArticuloAsync("Piñón pedido prueba", costo: 1000, publico: 100);
        await StockAsync(articulo.Id, 10);
        var cliente = await ClienteAsync("Cliente pedido", "Monotributo", "Publico", cuentaCorriente: true);

        var conPago = await admin.PostAsJsonAsync("/comprobantes",
            new NuevoComprobanteDto("NotaPedido", cliente.Id, [new(articulo.Id, 4)], [Efectivo(9680)]), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, conPago.StatusCode);

        var pedido = await ConfirmarAsync(new NuevoComprobanteDto("NotaPedido", cliente.Id, [new(articulo.Id, 4)], []));
        Assert.Equal(("Nota de pedido", 9680m), (pedido.Nombre, pedido.Total));
        Assert.StartsWith("NP 0001-", pedido.NumeroCompleto);

        var enVenta = await ArticuloVentaAsync(articulo.Codigo, cliente.Id);
        Assert.Equal((10m, 4m), (enVenta.Stock, enVenta.Comprometido));

        // Hasta que no se confirma en la planilla, no hay nada para facturar.
        Assert.Empty(await PendientesAsync(cliente.Id));
        var renglon = Assert.Single(pedido.Items);
        var confirmado = await admin.PutAsJsonAsync($"/comprobantes/{pedido.Id}/nota-pedido",
            new EditarNotaPedidoDto([new(renglon.Id, null, 4, 4)]), Ct);
        Assert.Equal(HttpStatusCode.OK, confirmado.StatusCode);

        var pendientes = await PendientesAsync(cliente.Id);
        var item = Assert.Single(Assert.Single(pendientes).Items);
        Assert.Equal((4m, 2420m), (item.Pendiente, item.PrecioUnitario));

        // Se facturan 3 de los 4: el stock baja 3 y queda 1 comprometido.
        await ConfirmarAsync(new NuevoComprobanteDto("Factura", cliente.Id,
            [new(articulo.Id, 3, item.PrecioUnitario, ItemOrigenId: item.ItemId)], [Efectivo(7260)]));
        enVenta = await ArticuloVentaAsync(articulo.Codigo, cliente.Id);
        Assert.Equal((7m, 1m), (enVenta.Stock, enVenta.Comprometido));
        Assert.Equal(1m, Assert.Single(Assert.Single(await PendientesAsync(cliente.Id)).Items).Pendiente);

        // No se puede facturar más de lo que queda.
        var deMas = await admin.PostAsJsonAsync("/comprobantes", new NuevoComprobanteDto("Factura", cliente.Id,
            [new(articulo.Id, 2, item.PrecioUnitario, ItemOrigenId: item.ItemId)], [Efectivo(4840)]), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, deMas.StatusCode);
        Assert.Contains("confirmado sin facturar", await deMas.Content.ReadAsStringAsync(Ct));

        // Anulado, deja de comprometer y de aparecer pendiente.
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/comprobantes/{pedido.Id}/anular", null, Ct)).StatusCode);
        Assert.Equal(0m, (await ArticuloVentaAsync(articulo.Codigo, cliente.Id)).Comprometido);
        Assert.Empty(await PendientesAsync(cliente.Id));
    }

    [Fact]
    public async Task En_la_planilla_se_confirma_lo_que_hay_y_se_corrigen_los_renglones()
    {
        var camara = await ArticuloAsync("Neumatico planilla", costo: 1000, publico: 100); // $ 2.420 con IVA
        var bujia = await ArticuloAsync("Bujia planilla", costo: 500, publico: 100);    // $ 1.210 con IVA
        var filtro = await ArticuloAsync("Filtro planilla", costo: 200, publico: 100);  // $ 484 con IVA
        var cliente = await ClienteAsync("Taller planilla", "Monotributo", "Publico", cuentaCorriente: true);
        var pedido = await ConfirmarAsync(new NuevoComprobanteDto("NotaPedido", cliente.Id, [new(camara.Id, 10), new(bujia.Id, 2)], []));
        Assert.All(pedido.Items, i => Assert.Equal(0m, i.CantidadConfirmada));

        var planilla = await admin.GetFromJsonAsync<PaginaDto<NotaPedidoResumenDto>>("/comprobantes/notas-pedido?texto=Taller planilla", Ct);
        var fila = Assert.Single(planilla!.Items);
        Assert.Equal((12m, 0m, 0m), (fila.Pedido, fila.Confirmado, fila.Facturado));

        // Pidió 10 cámaras y hay 7; la bujía se borra y se agrega un filtro.
        var camaraItem = pedido.Items.Single(i => i.ArticuloId == camara.Id);
        var respuesta = await admin.PutAsJsonAsync($"/comprobantes/{pedido.Id}/nota-pedido",
            new EditarNotaPedidoDto([new(camaraItem.Id, null, 10, 7), new(null, filtro.Id, 3, 3)]), Ct);
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var corregido = (await respuesta.Content.ReadFromJsonAsync<ComprobanteDto>(Ct))!;
        Assert.Equal(2, corregido.Items.Count);
        Assert.Equal(10 * 2420m + 3 * 484m, corregido.Total);

        // La factura trae solo lo confirmado: 7 cámaras, no 10.
        var pendientes = Assert.Single(await PendientesAsync(cliente.Id));
        Assert.Equal(7m, pendientes.Items.Single(i => i.Articulo.Id == camara.Id).Pendiente);
        Assert.Equal(3m, pendientes.Items.Single(i => i.Articulo.Id == filtro.Id).Pendiente);

        // Lo facturado no se puede sacar.
        var itemCamara = pendientes.Items.Single(i => i.Articulo.Id == camara.Id);
        await ConfirmarAsync(new NuevoComprobanteDto("Factura", cliente.Id,
            [new(camara.Id, 7, itemCamara.PrecioUnitario, ItemOrigenId: itemCamara.ItemId)], [Efectivo(7 * 2420m)]));
        var borrarFacturado = await admin.PutAsJsonAsync($"/comprobantes/{pedido.Id}/nota-pedido",
            new EditarNotaPedidoDto([new(corregido.Items.Single(i => i.ArticuloId == filtro.Id).Id, null, 3, 3)]), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, borrarFacturado.StatusCode);
        var confirmarDeMas = await admin.PutAsJsonAsync($"/comprobantes/{pedido.Id}/nota-pedido",
            new EditarNotaPedidoDto([new(camaraItem.Id, null, 10, 11), new(corregido.Items.Single(i => i.ArticuloId == filtro.Id).Id, null, 3, 3)]), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, confirmarDeMas.StatusCode);
    }

    [Fact]
    public async Task El_remito_se_factura_despues_y_el_stock_lo_baja_la_factura()
    {
        var articulo = await ArticuloAsync("Cadena remito prueba", costo: 1000, publico: 100);
        await StockAsync(articulo.Id, 5);
        var cliente = await ClienteAsync("Cliente remito", "ResponsableInscripto", "Publico", cuentaCorriente: true);
        var otro = await ClienteAsync("Otro cliente remito", "ConsumidorFinal", "Publico");

        var remito = await ConfirmarAsync(new NuevoComprobanteDto("Remito", cliente.Id, [new(articulo.Id, 2)], []));
        Assert.StartsWith("RE 0001-", remito.NumeroCompleto);
        Assert.Equal(5m, (await ArticuloVentaAsync(articulo.Codigo, cliente.Id)).Stock);

        var item = Assert.Single(Assert.Single(await PendientesAsync(cliente.Id)).Items);
        var aOtro = await admin.PostAsJsonAsync("/comprobantes", new NuevoComprobanteDto("Factura", otro.Id,
            [new(articulo.Id, 2, ItemOrigenId: item.ItemId)], [Efectivo(4840)]), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, aOtro.StatusCode);

        var factura = await ConfirmarAsync(new NuevoComprobanteDto("Factura", cliente.Id,
            [new(articulo.Id, 2, item.PrecioUnitario, ItemOrigenId: item.ItemId)], [new("CuentaCorriente", 4840)]));
        Assert.Equal(4840m, factura.Total);
        Assert.Equal(3m, (await ArticuloVentaAsync(articulo.Codigo, cliente.Id)).Stock);
        Assert.Empty(await PendientesAsync(cliente.Id));

        var anularFactura = await admin.PostAsync($"/comprobantes/{factura.Id}/anular", null, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, anularFactura.StatusCode);
    }

    // ---------- Condición de venta, vendedor, lista, flete y remito ----------

    [Fact]
    public async Task Factura_en_cuenta_corriente_va_toda_a_la_cuenta_y_el_consumidor_final_no_puede()
    {
        var articulo = await ArticuloAsync("Espejo cta cte prueba", costo: 1000, publico: 100);
        var taller = await ClienteAsync("Taller cta cte", "Monotributo", "Publico", cuentaCorriente: true, limite: 5000);
        var consumidor = await ClienteAsync("Consumidor cta cte", "ConsumidorFinal", "Publico");

        var factura = await ConfirmarAsync(new NuevoComprobanteDto("Factura", taller.Id, [new(articulo.Id, 1)], [], CondicionVenta: "CuentaCorriente"));
        Assert.Equal(("CuentaCorriente", 2420m), (factura.CondicionVenta, factura.ImporteCuentaCorriente));
        Assert.Equal("CuentaCorriente", Assert.Single(factura.Pagos).Medio);

        var deMas = await admin.PostAsJsonAsync("/comprobantes",
            new NuevoComprobanteDto("Factura", taller.Id, [new(articulo.Id, 2)], [], CondicionVenta: "CuentaCorriente"), Ct);
        Assert.Contains("límite de crédito", await deMas.Content.ReadAsStringAsync(Ct));

        var cf = await admin.PostAsJsonAsync("/comprobantes",
            new NuevoComprobanteDto("Factura", consumidor.Id, [new(articulo.Id, 1)], [], CondicionVenta: "CuentaCorriente"), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, cf.StatusCode);
        Assert.Contains("no tiene cuenta corriente", await cf.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task El_vendedor_tiene_codigo_y_la_factura_toma_el_del_cliente()
    {
        var creado = await admin.PostAsJsonAsync("/usuarios",
            new CrearUsuarioDto("vendedorp", "Vendedor De Prueba", "Vendedor", "1234", null, EsVendedor: true), Ct);
        var usuario = (await creado.Content.ReadFromJsonAsync<UsuarioDto>(Ct))!;
        Assert.Matches("^\\d{5}$", usuario.CodigoVendedor!);

        var vendedores = await admin.GetFromJsonAsync<List<VendedorDto>>("/ventas/vendedores", Ct);
        Assert.Contains(vendedores!, v => v.Usuario == "vendedorp" && v.Codigo == usuario.CodigoVendedor);

        var datos = new GuardarClienteDto(null, "Cliente con vendedor", null, null, "ConsumidorFinal",
            null, null, null, null, null, null, "Publico", 0, 0, false, null, null, Vendedor: "vendedorp");
        var cliente = (await (await admin.PostAsJsonAsync("/clientes", datos, Ct)).Content.ReadFromJsonAsync<ClienteDto>(Ct))!;
        Assert.Equal("vendedorp", cliente.Vendedor);

        var articulo = await ArticuloAsync("Faro vendedor prueba", costo: 1000, publico: 100);
        var factura = await ConfirmarAsync(new NuevoComprobanteDto("Factura", cliente.Id, [new(articulo.Id, 1)], [Efectivo(2420)]));
        Assert.Equal("vendedorp", factura.Vendedor);

        var inventado = await admin.PostAsJsonAsync("/comprobantes",
            new NuevoComprobanteDto("Factura", cliente.Id, [new(articulo.Id, 1)], [Efectivo(2420)], Vendedor: "nadie"), Ct);
        Assert.Equal(HttpStatusCode.BadRequest, inventado.StatusCode);
    }

    [Fact]
    public async Task Otra_lista_flete_y_genera_remito()
    {
        var articulo = await ArticuloAsync("Guardabarro lista prueba", costo: 1000, publico: 100, mayorista: 50);
        var cliente = await ClienteAsync("Cliente lista", "ConsumidorFinal", "Publico", descuento: 10);

        var mayorista = (await admin.GetFromJsonAsync<ArticuloVentaDto>(
            $"/ventas/articulos/codigo/{articulo.Codigo}?clienteId={cliente.Id}&lista=Mayorista", Ct))!;
        Assert.Equal(1500m, mayorista.PrecioNeto); // en otra lista no va el descuento del cliente

        var factura = await ConfirmarAsync(new NuevoComprobanteDto("Factura", cliente.Id, [new(articulo.Id, 1)], [Efectivo(1815 + 121)],
            Lista: "Mayorista", Flete: 121, GeneraRemito: true, Bultos: 2));
        Assert.Equal((1936m, 1600m, 336m, 121m), (factura.Total, factura.Neto, factura.Iva21, factura.Flete));
        Assert.Equal("Mayorista", factura.Lista);

        var remito = await admin.GetFromJsonAsync<ComprobanteDto>($"/comprobantes/{factura.RemitoId}", Ct);
        Assert.Equal(("Remito", 2, 1m), (remito!.Nombre, remito.Bultos, remito.Items[0].CantidadFacturada));
        Assert.Empty(await PendientesAsync(cliente.Id));
    }

    // ---------- Ayudas ----------

    private static NuevoPagoDto Efectivo(decimal importe) => new("Efectivo", importe);

    private async Task<List<PendienteFacturarDto>> PendientesAsync(Guid cliente) =>
        (await admin.GetFromJsonAsync<List<PendienteFacturarDto>>($"/comprobantes/pendientes?clienteId={cliente}", Ct))!;

    private async Task<HttpClient> EnModoAsync(string modo, string clave)
    {
        var respuesta = await admin.PostAsJsonAsync("/auth/modo", new CambioModoDto(modo, clave), Ct);
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var http = api.Fabrica.CreateClient();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            (await respuesta.Content.ReadFromJsonAsync<Token>(Ct))!.AccessToken);
        return http;
    }

    private async Task<ComprobanteDto> ConfirmarAsync(NuevoComprobanteDto pedido)
    {
        var respuesta = await admin.PostAsJsonAsync("/comprobantes", pedido, Ct);
        Assert.True(respuesta.StatusCode == HttpStatusCode.Created, await respuesta.Content.ReadAsStringAsync(Ct));
        return (await respuesta.Content.ReadFromJsonAsync<ComprobanteDto>(Ct))!;
    }

    private async Task<ArticuloVentaDto> ArticuloVentaAsync(string codigo, Guid cliente) =>
        (await admin.GetFromJsonAsync<ArticuloVentaDto>($"/ventas/articulos/codigo/{codigo}?clienteId={cliente}", Ct))!;

    private async Task<List<string>> BuscarAsync(string texto, Guid cliente) =>
        (await admin.GetFromJsonAsync<BusquedaArticulosDto<ArticuloVentaDto>>($"/ventas/articulos?texto={Uri.EscapeDataString(texto)}&clienteId={cliente}", Ct))!
            .Articulos.Select(a => a.Descripcion).ToList();

    private async Task<ArticuloDto> ArticuloAsync(
        string descripcion, decimal costo, decimal publico, decimal? mayorista = null, decimal? topeMayorista = null, bool permiteNegativo = true)
    {
        var datos = new GuardarArticuloDto(null, descripcion, null, null, null, "Pesos", costo, publico, mayorista, "General", null, null, null, 0, null,
            PermiteStockNegativo: permiteNegativo, DescuentoMaximoMayorista: topeMayorista);
        var respuesta = await admin.PostAsJsonAsync("/articulos", datos, Ct);
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        return (await respuesta.Content.ReadFromJsonAsync<ArticuloDto>(Ct))!;
    }

    private async Task StockAsync(Guid articulo, decimal cantidad)
    {
        var depositos = await admin.GetFromJsonAsync<List<DepositoDto>>("/depositos", Ct);
        var respuesta = await admin.PostAsJsonAsync("/stock/ajustes",
            new NuevoAjusteStockDto(articulo, depositos![0].Id, "Ingreso", cantidad, "AjusteManual"), Ct);
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
    }

    private async Task<ClienteDto> ClienteAsync(
        string razonSocial, string condicion, string lista, decimal descuento = 0, bool cuentaCorriente = false, decimal? limite = null)
    {
        var datos = new GuardarClienteDto(null, razonSocial, null, condicion == "ConsumidorFinal" ? null : "20123456786", condicion,
            null, null, null, null, null, null, lista, descuento, 0, cuentaCorriente, limite, null);
        var respuesta = await admin.PostAsJsonAsync("/clientes", datos, Ct);
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        return (await respuesta.Content.ReadFromJsonAsync<ClienteDto>(Ct))!;
    }

    private sealed record Token(string AccessToken);

    private sealed record SesionModo(string Usuario, string Modo);
}
