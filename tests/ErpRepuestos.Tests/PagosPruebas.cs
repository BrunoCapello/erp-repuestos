using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;
using ErpRepuestos.Contratos.Compras;
using ErpRepuestos.Contratos.Tesoreria;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Ventas;

namespace ErpRepuestos.Tests;

/// <summary>Cuenta corriente de proveedores y pagos, con datos inventados.</summary>
public sealed class PagosPruebas(BaseDeDatosDePrueba bd) : PruebasConApi(bd)
{
    private static long numero = 5000;

    private static readonly DateOnly Hoy = DateOnly.FromDateTime(DateTime.Today);

    private Task<ProveedorDto> ProveedorAsync(string razon) => EnviarAsync<ProveedorDto>("/proveedores", new GuardarProveedorDto(null, razon, null, null, "ConsumidorFinal"));

    /// <summary>Una factura C (sin IVA) por el importe justo.</summary>
    private Task<CompraDto> CompraAsync(ProveedorDto p, decimal importe, string tipo = "Factura", HttpClient? http = null, DateOnly? vence = null) =>
        EnviarAsync<CompraDto>("/compras/comprobantes", new NuevaCompraDto(tipo, p.Id,
            [new NuevoItemCompraDto(null, "Mercadería", tipo == "NotaCredito" ? -1 : 1, importe)], "C", 1, Interlocked.Increment(ref numero), Fecha: vence, FechaVencimiento: vence), http);

    private Task<CuentaCorrienteDto> CuentaAsync(ProveedorDto p, HttpClient? http = null) => LeerAsync<CuentaCorrienteDto>($"/compras/cuentas/{p.Id}", http);

    private async Task<decimal> SaldoAsync(ProveedorDto p) => (await LeerAsync<SaldoProveedorDto>($"/compras/proveedores/{p.Id}/saldo")).Saldo;

    private static NuevoReciboDto Pago(ProveedorDto p, IReadOnlyList<AplicacionDto> aplicaciones, params NuevoPagoDto[] medios) => new(p.Id, aplicaciones, medios);

    private static AplicacionDto De(CompraDto c, decimal importe, decimal descuento = 0) => new("Comprobante", c.Id, importe, descuento);

    private Task<ReciboDto> PagarAsync(NuevoReciboDto datos, HttpClient? http = null) => EnviarAsync<ReciboDto>("/compras/pagos", datos, http);

    private static NuevoPagoDto Plata(decimal importe) => new("Efectivo", importe);

    private async Task<ChequeDto> ChequeEnCarteraAsync(string numeroCheque, decimal importe)
    {
        var c = await ClienteAsync("Taller del cheque " + numeroCheque, "Monotributo", cuentaCorriente: true);
        return await EnviarAsync<ChequeDto>("/cheques", new NuevoChequeDto(c.Id, importe, Hoy, new GuardarChequeDto("Banco Inventado", numeroCheque, Hoy, new DatosChequeDto())));
    }

    private Task<CuentaBancariaDto> BancoAsync(string nombre) =>
        EnviarAsync<CuentaBancariaDto>("/cuentas-bancarias", new GuardarCuentaBancariaDto(nombre, "Banco Inventado", null, nombre, null, "Pesos", null, true));

    [Fact]
    public async Task Se_paga_una_factura_en_partes_con_descuento_y_queda_a_cuenta()
    {
        var p = await ProveedorAsync("Pagos Uno");
        var f = await CompraAsync(p, 1000);
        var nc = await CompraAsync(p, 100, "NotaCredito");
        Assert.Equal(900, (await CuentaAsync(p)).TotalComprobantes);

        var uno = await PagarAsync(Pago(p, [De(f, 400, 50), De(nc, -100)], Plata(300)));
        Assert.StartsWith("OP 0001-", uno.NumeroCompleto);
        Assert.Equal((300m, 50m, 0m), (uno.Total, uno.Descuento, uno.ACuenta));
        Assert.Equal(550, Assert.Single((await CuentaAsync(p)).Partidas).Deuda);

        await RechazaAsync("/compras/pagos", Pago(p, [De(f, 600)], Plata(600)), "se debe");
        await RechazaAsync("/compras/pagos", Pago(p, [De(f, 550)], Plata(500)), "no alcanza");
        await RechazaAsync("/compras/pagos", Pago(p, []), "pago a cuenta");
        await RechazaAsync("/compras/pagos", Pago(p, [], new NuevoPagoDto("Tarjeta", 10, "Débito", "1")), "A un proveedor");

        // Se paga de más: lo que sobra queda a favor y se usa en el próximo.
        var dos = await PagarAsync(Pago(p, [De(f, 550)], Plata(700)));
        Assert.Equal(150, dos.ACuenta);
        Assert.Equal(-150, await SaldoAsync(p));
        var otra = await CompraAsync(p, 150);
        var credito = (await CuentaAsync(p)).Partidas.Single(x => x.Origen == "Recibo");
        await PagarAsync(Pago(p, [De(otra, 150), new AplicacionDto("Recibo", credito.Id, -150)]));
        Assert.Equal(0, await SaldoAsync(p));
        Assert.Empty((await CuentaAsync(p)).Partidas);

        // Lo que ya se usó no se puede anular.
        await RechazaAsync($"/compras/pagos/{dos.Id}/anular", new AnularDto("x"), "a cuenta");
        await RechazaAsync($"/compras/comprobantes/{f.Id}/anular", new AnularDto("x"), "Ya est");
        Assert.True((await EnviarAsync<ReciboDto>($"/compras/pagos/{uno.Id}/anular", new AnularDto("Mal cargado"))).Anulado);
        Assert.Equal(350, await SaldoAsync(p));

        // Lo que se le debe va al haber.
        var m = await LeerAsync<MovimientosCuentaDto>($"/compras/cuentas/{p.Id}/movimientos");
        Assert.Equal((800m, 1150m, 350m), (m.TotalDebe, m.TotalHaber, m.SaldoFinal));
    }

    [Fact]
    public async Task Paga_con_cheques_de_la_cartera_y_propios_y_al_anular_vuelven()
    {
        var p = await ProveedorAsync("Pagos Dos");
        var f = await CompraAsync(p, 1000);
        var banco = await BancoAsync("Cuenta de pagos");
        var cheque = await ChequeEnCarteraAsync("70001", 600);
        Assert.Contains(await LeerAsync<List<ChequeDto>>("/compras/pagos/cartera"), c => c.Id == cheque.Id);

        NuevoPagoDto tercero = new("Cheque", 0, ChequeId: cheque.Id), propio = new("ChequePropio", 300, Numero: "15", Fecha: Hoy.AddDays(30), CuentaId: banco.Id);
        var transferencia = new NuevoPagoDto("Transferencia", 100, "Cuenta de pagos", "op 9");
        await RechazaAsync("/compras/pagos", Pago(p, [De(f, 1000)], tercero, propio, propio), "dos veces");
        await RechazaAsync("/compras/pagos", Pago(p, [], new NuevoPagoDto("Cheque", 600, "Banco", "1", Fecha: Hoy)), "de la cartera");
        var pago = await PagarAsync(Pago(p, [De(f, 1000)], tercero, propio, transferencia));
        Assert.Equal(1000, pago.Total);
        var fila = (await LeerAsync<List<ReciboResumenDto>>("/compras/pagos?razonSocial=Pagos%20Dos")).Single();
        Assert.Equal((600m, 300m, 100m), (fila.Cheque, fila.ChequePropio, fila.Transferencia));

        var entregado = (await LeerAsync<List<ChequeDto>>("/cheques?estado=Entregado&numero=70001")).Single();
        Assert.Equal("Pagos Dos", entregado.Destino);
        var emitido = (await LeerAsync<List<ChequePropioDto>>($"/cheques-propios?cuentaId={banco.Id}")).Single();
        Assert.True(emitido.DePago);
        Assert.Equal(900, (await CuentaAsync(p)).TotalCheques);
        Assert.Contains((await LeerAsync<MovimientosFondosDto>($"/fondos/movimientos?cuentaId={banco.Id}")).Movimientos, x => x is { Concepto: "Pago a proveedor", Egreso: 100 });
        await RechazaAsync("/compras/pagos", Pago(p, [], tercero), "ya no est");
        await RechazaAsync($"/cheques-propios/{emitido.Id}/anular", new AnularDto("x"), "pago a un proveedor");

        // Los dos vuelven rechazados: se le deben de nuevo, y el cliente vuelve a deber el suyo.
        await EnviarAsync<ChequeDto>($"/cheques/{cheque.Id}/rechazar", new RechazarChequeDto("Sin fondos"));
        await EnviarAsync<ChequePropioDto>($"/cheques-propios/{emitido.Id}/rechazar", new AnularDto("Firma"));
        Assert.Equal(900, await SaldoAsync(p));
        var partidas = (await CuentaAsync(p)).Partidas;
        Assert.Equal(["Cheque", "ChequePropio"], partidas.Select(x => x.Origen).Order());
        await RechazaAsync($"/compras/pagos/{pago.Id}/anular", new AnularDto("x"), "rechazado");
        var arreglo = await PagarAsync(Pago(p, partidas.Select(x => new AplicacionDto(x.Origen, x.Id, x.Deuda)).ToList(), Plata(900)));
        Assert.Contains(arreglo.Aplicaciones, a => a.Comprobante.StartsWith("Cheque propio rechazado"));
        await RechazaAsync($"/cheques/{cheque.Id}/deshacer-rechazo", new { }, "ya se le pag");
        await RechazaAsync($"/cheques-propios/{emitido.Id}/pendiente", new { }, "ya se le pag");

        await EnviarAsync<ReciboDto>($"/compras/pagos/{arreglo.Id}/anular", new AnularDto("Era otro"));
        await EnviarAsync<ChequeDto>($"/cheques/{cheque.Id}/deshacer-rechazo", new { });
        await EnviarAsync<ChequePropioDto>($"/cheques-propios/{emitido.Id}/pendiente", new { });
        await EnviarAsync<ReciboDto>($"/compras/pagos/{pago.Id}/anular", new AnularDto("Mal hecho"));
        Assert.Equal(1000, await SaldoAsync(p));
        Assert.Contains(await LeerAsync<List<ChequeDto>>("/compras/pagos/cartera"), c => c.Id == cheque.Id && c.Destino is null);
        Assert.Equal("Anulado", (await LeerAsync<List<ChequePropioDto>>($"/cheques-propios?cuentaId={banco.Id}&anulados=true")).Single().Estado);
    }

    [Fact]
    public async Task La_consulta_muestra_totales_usuario_y_dias_ponderados()
    {
        var p = await ProveedorAsync("Pagos Consulta");
        var vencida = await CompraAsync(p, 1000, vence: Hoy.AddDays(-10));
        var alDia = await CompraAsync(p, 500, vence: Hoy);
        var banco = await BancoAsync("Cuenta de consulta");

        // Pagó 1000 con 10 días de atraso y 250 en término: 8 días. El cheque es la mitad del pago, a 30 días: 15 más.
        var pago = await PagarAsync(Pago(p, [De(vencida, 1000), De(alDia, 250)], Plata(625),
            new NuevoPagoDto("ChequePropio", 625, Numero: "700", Fecha: Hoy.AddDays(30), CuentaId: banco.Id)));
        Assert.Equal(23, pago.Ponderado);
        Assert.Equal([(1000m, 1000m), (500m, 250m)], pago.Aplicaciones.Select(a => (a.Total, a.Importe)));

        // Una factura pagada el día que vence da cero, y un pago a cuenta en efectivo no tiene días.
        var enTermino = await CompraAsync(p, 100, vence: Hoy);
        var aCuenta = await PagarAsync(Pago(p, [], Plata(40)));
        Assert.Null(aCuenta.Ponderado);
        var justo = await PagarAsync(new NuevoReciboDto(p.Id, [De(enTermino, 100)], [Plata(100)], Hoy));
        Assert.Equal(0, justo.Ponderado);

        Task<List<ReciboResumenDto>> Buscar(string filtro) => LeerAsync<List<ReciboResumenDto>>("/compras/pagos?" + filtro);
        var fila = (await Buscar($"codigo={p.Codigo}&numero={pago.NumeroCompleto.Split('-')[^1]}")).Single();
        Assert.Equal((23m, pago.Usuario), (fila.Ponderado, fila.Usuario));
        Assert.Equal(3, (await Buscar("razonSocial=pagos%20consulta")).Count);
        Assert.Empty(await Buscar($"codigo={p.Codigo}&razonSocial=Otro"));
        Assert.Empty(await Buscar($"codigo={p.Codigo}&cuit=30-99"));

        var vm = new PlanillaCobrosViewModel(new ClienteApi(Admin).CuentasProveedores, puedeAnular: false) { Codigo = p.Codigo, Numero = pago.NumeroCompleto.Split(' ')[^1] };
        await vm.BuscarAsync();
        Assert.Null(vm.Error);
        await vm.AbrirAsync();
        Assert.Equal(1250, vm.TotalComprobantes);
        string Total(string nombre) => vm.TotalesDetalle.Single(t => t.Nombre == nombre).Valor;
        Assert.Equal((625m.ToString("N2"), 625m.ToString("N2"), 23m.ToString("N2")), (Total("Efectivo"), Total("Cheques"), Total("Días ponderados")));
        vm.Numero = "abc";
        await vm.BuscarAsync();
        Assert.Contains("número", vm.Error);
    }

    [Fact]
    public async Task Cada_circuito_tiene_su_cuenta_y_en_gris_no_se_paga()
    {
        var p = await ProveedorAsync("Pagos Tres");
        await CompraAsync(p, 100, vence: Hoy.AddDays(-45));
        var negro = await EnModoAsync("Negro");
        var enNegro = await CompraAsync(p, 70, http: negro);
        var gris = await EnModoAsync("Gris");
        Assert.Equal(70, (await CuentaAsync(p, negro)).TotalDeuda);
        Assert.Equal(170, (await CuentaAsync(p, gris)).TotalDeuda);
        await RechazaAsync("/compras/pagos", Pago(p, [De(enNegro, 70)], Plata(70)), "Actualiz");
        await RechazaAsync("/compras/pagos", Pago(p, [], Plata(70)), "modo gris", gris);
        Assert.StartsWith("OP 0002-", (await PagarAsync(Pago(p, [De(enNegro, 70)], Plata(70)), negro)).NumeroCompleto);

        var deuda = Assert.Single(await LeerAsync<List<DeudaDto>>("/compras/deudas?texto=Pagos%20Tres&vencidas=true"));
        Assert.Equal((100m, 100m), (deuda.Hasta60, deuda.Saldo));
    }

    [Fact]
    public async Task La_pantalla_paga_con_la_cartera_y_propone_el_numero_de_cheque()
    {
        var p = await ProveedorAsync("Pagos Pantalla");
        var f = await CompraAsync(p, 1000);
        var banco = await BancoAsync("Cuenta de pantalla");
        await EnviarAsync<ChequeraDto>("/chequeras", new GuardarChequeraDto(banco.Id, "1", 50, 60, false));
        await ChequeEnCarteraAsync("80001", 250);

        var cliente = new ClienteApi(Admin);
        var vm = new CuentaCorrienteViewModel(cliente.CuentasProveedores, () => Task.FromResult<decimal?>(1000m), puedeCobrar: true);
        await vm.Medios.CargarOpcionesAsync(cliente, cliente);
        Assert.Equal(Titulos.CuentaProveedores, vm.Titulo);

        // Como al grabar una factura de contado: se abre directo en los medios de pago.
        await vm.PagarComprobanteAsync(new CuentaElegida(p.Id, p.Codigo, p.RazonSocial, null), f.Id);
        Assert.True(vm.MostrarCobro);
        Assert.Equal(1000, vm.Medios.Total);
        Assert.DoesNotContain(vm.Medios.Renglones, r => r.EsTarjeta);

        vm.Medios.ElegirCartera();
        Assert.Equal("", vm.Medios.EnCartera.Single(c => c.Dato.Numero == "80001").Condicion);
        var marcas = new ChequeElegible(vm.Medios.EnCartera[0].Dato with { Datos = new(NoALaOrden: true, Cruzado: true) });
        Assert.Equal((true, "No a la orden, Cruzado"), (marcas.NoALaOrden, marcas.Condicion));
        vm.Medios.EnCartera.Single(c => c.Dato.Numero == "80001").Marcado = true;
        Assert.Equal(250, vm.Medios.TotalMarcado);
        vm.Medios.AceptarCartera();
        Assert.Equal(750, vm.Medios.Diferencia);

        var propio = vm.Medios.Primero(MedioPago.ChequePropio);
        propio.CuentaCheque = vm.Medios.CuentasCheque.Single(c => c.Id == banco.Id);
        Assert.Equal("50", propio.Numero);
        propio.Monto = 500;
        vm.Medios.Agregar(propio);
        var segundo = vm.Medios.Renglones[vm.Medios.Renglones.IndexOf(propio) + 1];
        Assert.Equal("51", segundo.Numero);
        vm.Medios.Completar(segundo);
        await vm.ConfirmarCobroAsync();
        Assert.Null(vm.Error);
        Assert.StartsWith("OP 0001-", vm.Mensaje);
        Assert.Empty(vm.Renglones);
        Assert.Equal(3, vm.Cuenta!.Cheques.Count);

        var planilla = new PlanillaCobrosViewModel(cliente.CuentasProveedores, puedeAnular: true) { RazonSocial = "Pagos Pantalla" };
        await planilla.BuscarAsync();
        Assert.Equal((250m, 750m), (planilla.Totales.Cheque, planilla.Totales.ChequePropio));
        await planilla.AbrirAsync();
        Assert.StartsWith("Consulta de pago · OP", planilla.TextoTitulo);
        planilla.PedirAnular();
        planilla.MotivoAnulacion = "Prueba";
        await planilla.AnularAsync();
        Assert.True(planilla.Detalle!.Anulado);
    }
}
