using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;
using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Contratos.Compras;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Contratos.Inventario;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Compras;
using ErpRepuestos.Domain.Ventas;

namespace ErpRepuestos.Tests;

/// <summary>Orden de compra, facturas y notas de proveedores, con datos inventados.</summary>
public sealed class ComprasPruebas(BaseDeDatosDePrueba bd) : PruebasConApi(bd)
{
    private static long numero = 100;

    private Task<ProveedorDto> ProveedorAsync(string razon) => EnviarAsync<ProveedorDto>("/proveedores", new GuardarProveedorDto(null, razon, null, null, "ConsumidorFinal"));

    private static NuevaCompraDto Factura(ProveedorDto p, params NuevoItemCompraDto[] items) =>
        new("Factura", p.Id, items, "A", 3, Interlocked.Increment(ref numero));

    private static NuevaCompraDto Orden(ProveedorDto p, params NuevoItemCompraDto[] items) => new("OrdenCompra", p.Id, items);

    private Task<CompraDto> GrabarAsync(NuevaCompraDto datos, HttpClient? http = null) => EnviarAsync<CompraDto>("/compras/comprobantes", datos, http);

    private Task<CompraDto> AnularAsync(Guid id) => EnviarAsync<CompraDto>($"/compras/comprobantes/{id}/anular", new AnularDto("Mal cargada"));

    private Task<ArticuloDto> LeerArticuloAsync(Guid id) => LeerAsync<ArticuloDto>($"/articulos/{id}");

    private async Task<ArticuloCompraDto> SituacionAsync(ArticuloDto a) => await LeerAsync<ArticuloCompraDto>($"/compras/articulos/codigo/{a.Codigo}");

    private async Task<decimal> SaldoAsync(ProveedorDto p, HttpClient? http = null) => (await LeerAsync<SaldoProveedorDto>($"/compras/proveedores/{p.Id}/saldo", http)).Saldo;

    [Fact]
    public async Task La_fecha_y_el_vencimiento_se_cargan_del_papel()
    {
        var p = await ProveedorAsync("Fechas a mano");
        var a = await ArticuloAsync("ARTICULO CON FECHA A MANO");
        var vm = new CompraViewModel(new ClienteApi(Admin), TipoCompra.Factura, ModoTrabajo.Blanco, "x");
        string? foco = null;
        vm.FocoPedido += (campo, _) => foco = campo;
        await vm.IniciarAsync();
        await vm.Buscador.ElegirAsync(new CuentaElegida(p.Id, p.Codigo, p.RazonSocial, null));
        vm.Condicion = CompraViewModel.Condiciones[0];
        Assert.True(vm.Fecha is null && vm.FechaVencimiento is null);
        vm.Filas[0].Codigo = a.Codigo;
        await vm.BuscarArticuloAsync(vm.Filas[0]);
        (vm.Filas[0].Cantidad, vm.Filas[0].Precio, vm.PuntoVenta, vm.Numero) = (1, 100, 7, 880011);
        await vm.ConfirmarAsync();
        Assert.Equal("Fecha", foco);
        var emitida = DateTime.Today.AddDays(-3);
        vm.Fecha = emitida;
        await vm.ConfirmarAsync();
        Assert.Equal("Vence", foco);

        // De contado vence el mismo día; al volver a cuenta corriente hay que cargarlo.
        vm.Condicion = CompraViewModel.Condiciones[1];
        Assert.Equal(emitida, vm.FechaVencimiento);
        vm.Condicion = CompraViewModel.Condiciones[0];
        Assert.Null(vm.FechaVencimiento);
        vm.FechaVencimiento = emitida.AddDays(45);
        await vm.ConfirmarAsync();
        Assert.Null(vm.Error);
        Assert.Null(vm.Fecha);
    }

    [Fact]
    public async Task La_factura_entra_stock_promedia_el_costo_y_deja_la_deuda()
    {
        var p = await ProveedorAsync("Compras Uno");
        var a = await ArticuloAsync("Bujía de compra", costo: 100);

        var f = await GrabarAsync(Factura(p, new NuevoItemCompraDto(a.Id, null, 10, 100), new NuevoItemCompraDto(null, "Flete", 1, 200, PorcentajeIva: 27)) with { PercepcionIibb = 30 });
        Assert.Equal((1200m, 264m, 1494m), (f.Neto, f.Iva, f.Total)); // 1000×21 % + 200×27 % + percepción
        Assert.StartsWith("FA 0003-", f.NumeroCompleto);
        Assert.Equal(1494, await SaldoAsync(p));

        // 10 a 100 y 10 a 200 menos 10 %: promedio 140. El costo del artículo no cambia si no se tilda.
        await GrabarAsync(Factura(p, new NuevoItemCompraDto(a.Id, null, 10, 200, Bonificacion: 10)));
        var luego = await LeerArticuloAsync(a.Id);
        Assert.Equal((100m, 140m), (luego.Costo, luego.CostoPromedio));
        var hoy = await SituacionAsync(a);
        Assert.Equal(20, hoy.Stock);

        var tilde = await GrabarAsync(Factura(p, new NuevoItemCompraDto(a.Id, null, 1, 300, Bonificacion: 10, ActualizaCosto: true)));
        Assert.Equal(100, tilde.Items[0].PrecioAnterior);
        Assert.Equal(270, (await LeerArticuloAsync(a.Id)).Costo);
    }

    [Fact]
    public async Task La_orden_de_compra_se_recibe_en_partes()
    {
        var p = await ProveedorAsync("Compras Dos");
        var a = await ArticuloAsync("Cadena de compra", costo: 50);
        var oc = await GrabarAsync(Orden(p, new NuevoItemCompraDto(a.Id, null, 10, 50)));
        Assert.Matches(@"^OC \d{8}$", oc.NumeroCompleto);
        Assert.Equal("Pendiente", oc.Estado);
        Assert.Equal(0, await SaldoAsync(p));
        Assert.Equal((0m, 10m), ((await SituacionAsync(a)).Stock, (await SituacionAsync(a)).PorRecibir));

        var renglon = oc.Items[0].Id;
        var primera = await GrabarAsync(Factura(p, new NuevoItemCompraDto(a.Id, null, 7, 50, ItemOrdenId: renglon)));
        Assert.Equal("Parcial", (await LeerAsync<CompraDto>($"/compras/comprobantes/{oc.Id}")).Estado);
        Assert.Equal((7m, 3m), ((await SituacionAsync(a)).Stock, (await SituacionAsync(a)).PorRecibir));

        // Llega de más: se recibe igual y la orden queda completa.
        await GrabarAsync(Factura(p, new NuevoItemCompraDto(a.Id, null, 5, 50, ItemOrdenId: renglon)));
        Assert.Equal("Recibida", (await LeerAsync<CompraDto>($"/compras/comprobantes/{oc.Id}")).Estado);
        await RechazaAsync("/compras/comprobantes", Factura(p, new NuevoItemCompraDto(a.Id, null, 1, 50, ItemOrdenId: renglon)), "ya no lo espera");
        await RechazaAsync($"/compras/comprobantes/{oc.Id}/anular", new AnularDto("x"), "entera");

        // Al anular una factura, la orden vuelve a esperar.
        await AnularAsync(primera.Id);
        Assert.Equal((5m, 5m), ((await SituacionAsync(a)).Stock, (await SituacionAsync(a)).PorRecibir));
        Assert.Equal("Anulada", (await AnularAsync(oc.Id)).Estado);
        Assert.Equal(0, (await SituacionAsync(a)).PorRecibir);

        var otro = await ProveedorAsync("Compras Dos Bis");
        await RechazaAsync("/compras/comprobantes", Factura(otro, new NuevoItemCompraDto(a.Id, null, 1, 50, ItemOrdenId: renglon)), "no corresponde");
    }

    [Fact]
    public async Task Anular_una_factura_da_vuelta_stock_promedio_y_deuda()
    {
        var p = await ProveedorAsync("Compras Tres");
        var a = await ArticuloAsync("Filtro de compra", costo: 100);
        await GrabarAsync(Factura(p, new NuevoItemCompraDto(a.Id, null, 10, 100)));
        var mala = Factura(p, new NuevoItemCompraDto(a.Id, null, 10, 300));
        var f = await GrabarAsync(mala);
        Assert.Equal(200, (await LeerArticuloAsync(a.Id)).CostoPromedio);
        await RechazaAsync("/compras/comprobantes", mala, "cargado");

        var anulada = await AnularAsync(f.Id);
        Assert.True(anulada.Anulado);
        Assert.Equal((10m, 100m), ((await SituacionAsync(a)).Stock, (await LeerArticuloAsync(a.Id)).CostoPromedio));
        Assert.Equal(1210, await SaldoAsync(p));

        // Anulada la que estaba mal, el mismo número se puede volver a cargar.
        await GrabarAsync(mala);
        await RechazaAsync($"/compras/comprobantes/{f.Id}/anular", new AnularDto("x"), "Ya estaba anulado");
        await RechazaAsync($"/compras/comprobantes/{f.Id}/anular", new AnularDto(" "), "motivo");
    }

    [Fact]
    public async Task La_nota_de_credito_saca_stock_solo_si_se_devuelve_mercaderia()
    {
        var p = await ProveedorAsync("Compras Cuatro");
        var a = await ArticuloAsync("Espejo de compra", costo: 100);
        var f = await GrabarAsync(Factura(p, new NuevoItemCompraDto(a.Id, null, 10, 100)));
        NuevaCompraDto Nota(decimal cantidad, bool mueve) =>
            Factura(p, new NuevoItemCompraDto(a.Id, null, cantidad, 100)) with { Tipo = "NotaCredito", MueveStock = mueve, ComprobanteAsociadoId = f.Id };

        await RechazaAsync("/compras/comprobantes", Nota(2, true), "en negativo");
        var devolucion = await GrabarAsync(Nota(-2, true));
        Assert.Equal(-242, devolucion.Total);
        Assert.Equal(8, (await SituacionAsync(a)).Stock);
        await GrabarAsync(Nota(-1, false));
        Assert.Equal(8, (await SituacionAsync(a)).Stock);
        Assert.Equal(1210 - 242 - 121, await SaldoAsync(p));
        await RechazaAsync($"/compras/comprobantes/{f.Id}/anular", new AnularDto("x"), "primero la nota");

        var movimientos = await LeerAsync<List<MovimientoStockDto>>($"/stock/articulo/{a.Id}/movimientos");
        Assert.Contains(movimientos, m => m.Motivo == "DevolucionCompra" && m.Cantidad == -2);
    }

    [Fact]
    public async Task En_dolares_la_deuda_va_en_pesos()
    {
        var p = await ProveedorAsync("Compras Cinco");
        var a = await ArticuloAsync("Pistón de compra", costo: 100);
        var datos = Factura(p, new NuevoItemCompraDto(a.Id, null, 1, 10, ActualizaCosto: true)) with { Moneda = "Dolares" };
        await RechazaAsync("/compras/comprobantes", datos, "pactada");
        var f = await GrabarAsync(datos with { Cotizacion = 1500 });
        Assert.Equal((12.1m, 18_150m), (f.Total, f.TotalPesos));
        Assert.Equal(18_150, await SaldoAsync(p));
        Assert.Equal(15_000, (await LeerArticuloAsync(a.Id)).Costo);
    }

    [Fact]
    public async Task Cada_modo_tiene_lo_suyo()
    {
        var p = await ProveedorAsync("Compras Seis");
        var negro = await EnModoAsync("Negro");
        var gris = await EnModoAsync("Gris");
        var item = new NuevoItemCompraDto(null, "Varios", 1, 1000);

        // En negro el precio es final.
        var f = await GrabarAsync(Factura(p, item) with { Letra = "B" }, negro);
        Assert.Equal((0m, 1000m, 1000m), (f.Iva, f.Exento, f.Total));
        await GrabarAsync(Factura(p, item));
        Assert.Equal((1210m, 1000m, 2210m), (await SaldoAsync(p), await SaldoAsync(p, negro), await SaldoAsync(p, gris)));
        await RechazaAsync("/compras/comprobantes", Factura(p, item), "gris", gris);
        Assert.Equal(2, (await LeerAsync<List<CompraResumenDto>>($"/compras/comprobantes?proveedorId={p.Id}", gris)).Count);
        Assert.Single(await LeerAsync<List<CompraResumenDto>>($"/compras/comprobantes?proveedorId={p.Id}"));
    }

    [Fact]
    public async Task Los_faltantes_salen_del_minimo_y_de_lo_pedido()
    {
        var p = await ProveedorAsync("Compras Siete");
        var a = await ArticuloAsync("Retén de compra", costo: 100);
        var cliente = await ClienteAsync("Cliente de compras", "ResponsableInscripto", cuentaCorriente: true);
        await StockAsync(a.Id, 2);
        await ConfirmarAsync(new NuevoComprobanteDto("NotaPedido", cliente.Id, [new NuevoItemDto(a.Id, 5)], []));

        var falta = Assert.Single(await LeerAsync<List<ArticuloCompraDto>>("/compras/faltantes"), x => x.Id == a.Id);
        Assert.Equal((5m, 3m), (falta.Comprometido, falta.Sugerido));
        await GrabarAsync(Orden(p, new NuevoItemCompraDto(a.Id, null, 3, 100)));
        Assert.DoesNotContain(await LeerAsync<List<ArticuloCompraDto>>("/compras/faltantes"), x => x.Id == a.Id);
        Assert.Empty(await LeerAsync<List<ArticuloCompraDto>>($"/compras/faltantes?proveedorId={(await ProveedorAsync("Sin compras")).Id}&soloDelProveedor=true"));
    }

    [Fact]
    public async Task Desde_la_pantalla_se_pide_se_recibe_y_se_devuelve()
    {
        var p = await ProveedorAsync("Compras Ocho");
        await EnviarAsync<ProveedorDto>($"/proveedores/{p.Id}", p.Datos with { Bonificacion = 10 }, put: true);
        var a = await ArticuloAsync("Rulemán de compra", costo: 100);
        CompraViewModel Pantalla(TipoCompra tipo) => new(new ClienteApi(Admin), tipo, ModoTrabajo.Blanco, "Compras");

        var orden = Pantalla(TipoCompra.OrdenCompra);
        await orden.IniciarAsync();
        await orden.BuscarArticuloAsync(orden.Filas[0]);
        Assert.Contains("proveedor", orden.Error);
        orden.Buscador.Codigo = p.Codigo;
        await orden.Buscador.BuscarCodigoAsync();
        orden.Filas[0].Codigo = a.Codigo;
        await orden.BuscarArticuloAsync(orden.Filas[0]);
        Assert.Equal((100m, 100m, 10m), (orden.Filas[0].Precio, orden.Filas[0].PrecioAnterior, orden.Filas[0].Bonificacion));
        orden.Filas[0].Cantidad = 4;
        Assert.Equal((360m, 435.6m), (orden.Totales.Neto, orden.Totales.Total));
        await orden.ConfirmarAsync();
        Assert.Null(orden.Error);
        Assert.StartsWith("OC", orden.Mensaje);
        Assert.False(orden.HayProveedor);

        var factura = Pantalla(TipoCompra.Factura);
        CompraDto? aPagar = null;
        factura.PagoPedido += c => aPagar = c;
        await factura.IniciarAsync();
        await factura.Buscador.ElegirAsync(new CuentaElegida(p.Id, p.Codigo, p.RazonSocial, null));
        await factura.ListarParaTraerAsync();
        await factura.TraerElegidaAsync();
        Assert.Equal((4m, 100m), (factura.Filas[0].Cantidad, factura.Filas[0].Precio));

        // Un gasto sin artículo: nada coincide y queda como está escrito.
        factura.Filas[^1].Codigo = "Encomienda terminal";
        await factura.BuscarArticuloAsync(factura.Filas[^1]);
        Assert.Equal((true, "Encomienda terminal"), (factura.Filas[1].EsConcepto, factura.Filas[1].Descripcion));
        factura.Filas[1].Precio = 40;
        await factura.ConfirmarAsync();
        Assert.Contains("punto de venta", factura.Error);
        (factura.PuntoVenta, factura.Numero, factura.Fecha, factura.FechaVencimiento) = (2, 77, DateTime.Today, DateTime.Today);
        factura.Condicion = CompraViewModel.Condiciones[1];
        await factura.ConfirmarAsync();
        Assert.Null(factura.Error);
        Assert.Equal(484, aPagar!.Total);
        Assert.Equal(4, (await SituacionAsync(a)).Stock);

        var nota = Pantalla(TipoCompra.NotaCredito);
        await nota.IniciarAsync();
        await nota.TraerAsync(aPagar.Id);
        nota.QuitarFila(nota.Filas[1]);
        nota.Filas[0].Cantidad = 1; // se pasa sola a negativo
        (nota.PuntoVenta, nota.Numero, nota.Fecha, nota.FechaVencimiento) = (2, 5, DateTime.Today, DateTime.Today);
        await nota.ConfirmarAsync();
        Assert.Null(nota.Error);
        Assert.Equal(3, (await SituacionAsync(a)).Stock);

        var recibidas = new ComprasRecibidasViewModel(new ClienteApi(Admin), ordenes: false) { Texto = "Compras Ocho" };
        await recibidas.BuscarAsync();
        Assert.Equal(2, recibidas.Filas.Count);
        Assert.Equal(484 - 108.9m, recibidas.Total);
        recibidas.Seleccionada = recibidas.Filas.First(f => f.Tipo == "NotaCredito");
        await recibidas.AbrirAsync();
        recibidas.MotivoAnulacion = "Prueba";
        await recibidas.AnularAsync();
        Assert.False(recibidas.PuedeAnular);
        Assert.Equal(4, (await SituacionAsync(a)).Stock);
    }

    [Fact]
    public async Task La_factura_se_carga_por_el_codigo_de_origen_y_aprende_los_que_faltan()
    {
        var p = await ProveedorAsync("Compras Origen");
        var otro = await ProveedorAsync("Compras Otro Origen");
        Task<ArticuloDto> Con(string descripcion, params GuardarArticuloProveedorDto[] proveedores) => EnviarAsync<ArticuloDto>("/articulos",
            new GuardarArticuloDto(null, descripcion, null, null, null, "Pesos", 1000, 50, null, "General", null, null, null, 0, null, Proveedores: proveedores));
        var conocido = await Con("Acrílico de origen", new(p.Id, "AC-77/B"), new(otro.Id, "ZZ-1"));
        var gemeloA = await Con("Tornillo de origen A", new GuardarArticuloProveedorDto(p.Id, "T5"));
        var gemeloB = await Con("Tornillo de origen B", new GuardarArticuloProveedorDto(p.Id, "T5"));
        var nuevo = await Con("Espejo sin código de origen");

        var vm = new CompraViewModel(new ClienteApi(Admin), TipoCompra.Factura, ModoTrabajo.Blanco, "x");
        string? foco = null;
        vm.FocoPedido += (campo, _) => foco = campo;
        await vm.IniciarAsync();
        await vm.Buscador.ElegirAsync(new CuentaElegida(p.Id, p.Codigo, p.RazonSocial, null));

        // Sale con nuestro código.
        var fila = vm.Filas[0];
        fila.Codigo = " ac-77/b ";
        await vm.BuscarArticuloAsync(fila);
        Assert.Equal((conocido.Codigo, "AC-77/B", "Cantidad"), (fila.Codigo, fila.CodigoOrigen, foco));
        fila.Precio = 1200;
        Assert.Equal((1000m, 20m, "subió 20 %", "N"), (fila.PrecioAnterior, fila.Diferencia, fila.TextoDiferencia, fila.Actualiza));
        fila.Bonificacion = 25;
        Assert.True(fila.Bajo);
        fila.Bonificacion = null;
        fila.ActualizaCosto = true;
        vm.ConfirmarFila(fila);
        Assert.Equal("Codigo", foco);

        // El mismo código en dos artículos: se elige.
        vm.Filas[1].Codigo = "T5";
        await vm.BuscarArticuloAsync(vm.Filas[1]);
        Assert.True(vm is { MostrarSeleccion: true, PuedeSerGasto: false });
        Assert.Equal([gemeloA.Codigo, gemeloB.Codigo], vm.Resultados.Select(a => a.Codigo));
        vm.Resultado = vm.Resultados[1];
        vm.ElegirArticulo();
        Assert.Equal(gemeloB.Codigo, vm.Filas[1].Codigo);

        // El de otro proveedor no vale para este; se carga por el nuestro y queda guardado.
        vm.Filas[2].Codigo = "ZZ-1";
        await vm.BuscarArticuloAsync(vm.Filas[2]);
        Assert.Contains("todavía no está", vm.Error);
        Assert.Equal("Codigo", foco);
        Assert.False(vm.Filas[2].Cargado);
        vm.Filas[2].Codigo = nuevo.Codigo;
        await vm.BuscarArticuloAsync(vm.Filas[2]);
        Assert.Contains("ZZ-1 queda como código de origen", vm.Mensaje);

        (vm.PuntoVenta, vm.Numero, vm.Fecha, vm.FechaVencimiento) = (7, 7001, DateTime.Today, DateTime.Today);
        await vm.ConfirmarAsync();
        Assert.Null(vm.Error);
        var ficha = await LeerAsync<ArticuloDto>($"/articulos/{nuevo.Id}");
        Assert.Equal("ZZ-1", Assert.Single(ficha.Proveedores!).CodigoArticulo);
        Assert.Equal(1200, (await LeerAsync<ArticuloDto>($"/articulos/{conocido.Id}")).Costo);
        Assert.Equal(1000, ficha.Costo);

        // Un código que ya estaba no se pisa desde la compra.
        await GrabarAsync(Factura(p, new NuevoItemCompraDto(conocido.Id, null, 1, 10, CodigoOrigen: "OTRO")));
        Assert.Contains((await LeerAsync<ArticuloDto>($"/articulos/{conocido.Id}")).Proveedores!, x => x.CodigoArticulo == "AC-77/B");
        await RechazaAsync("/compras/comprobantes", Factura(p, new NuevoItemCompraDto(nuevo.Id, null, 1, 10, CodigoOrigen: new string('9', 51))), "hasta 50");
    }

    [Fact]
    public async Task Al_pasar_a_dolares_se_convierten_los_precios()
    {
        var p = await ProveedorAsync("Compras Nueve");
        var a = await ArticuloAsync("Corona de compra", costo: 3000);
        var vm = new CompraViewModel(new ClienteApi(Admin), TipoCompra.OrdenCompra, ModoTrabajo.Blanco, "x", () => Task.FromResult<decimal?>(1000));
        await vm.IniciarAsync();
        await vm.Buscador.ElegirAsync(new CuentaElegida(p.Id, p.Codigo, p.RazonSocial, null));
        vm.Filas[0].Codigo = a.Codigo;
        await vm.BuscarArticuloAsync(vm.Filas[0]);
        vm.Moneda = CompraViewModel.Monedas[1];
        Assert.Equal(3, vm.Filas[0].Precio);
        vm.Cotizacion = 1500;
        Assert.Equal((2m, 3630m), (vm.Filas[0].Precio, vm.TotalPesos));
        vm.Moneda = CompraViewModel.Monedas[0];
        Assert.Equal(3000, vm.Filas[0].Precio);
    }

    [Theory]
    [InlineData(0, null, 10, 50, 50)]
    [InlineData(-5, 80, 10, 50, 50)]
    [InlineData(10, 100, 10, 200, 150)]
    [InlineData(20, 150, -10, 200, 100)]
    [InlineData(5, 150, -10, 200, 150)]
    public void Promedio_ponderado(int stock, int? promedio, int cantidad, int costo, int esperado) =>
        Assert.Equal(esperado, CalculadoraCompra.Promedio(stock, promedio, cantidad, costo));

    [Fact]
    public void Los_totales_separan_cada_alicuota()
    {
        var t = CalculadoraCompra.Calcular(true, [new(2, 100, 10, 21), new(1, 100, 0, 10.5m), new(1, 50, 0, 0)], 10, 5);
        Assert.Equal((330m, 33m, 252m, 45m), (t.Subtotal, t.Descuento, t.Neto, t.Exento));
        Assert.Equal(34.02m + 9.45m, t.Iva);
        Assert.Equal(252 + 45 + 43.47m + 5, t.Total);
        Assert.False(CalculadoraCompra.DiscriminaIva(Circuito.Negro, "A"));
        Assert.False(CalculadoraCompra.DiscriminaIva(Circuito.Blanco, "C"));
    }
}
