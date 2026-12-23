using ErpRepuestos.Contratos.Clientes;
using ErpRepuestos.Contratos.Tesoreria;
using ErpRepuestos.Contratos.Ventas;

namespace ErpRepuestos.Tests;

public sealed class CuentaCorrientePruebas(BaseDeDatosDePrueba bd) : PruebasConApi(bd)
{
    private async Task<(ClienteDto Cliente, ComprobanteDto Factura)> DeudorAsync(string nombre, decimal cantidad = 1, decimal? limite = null, DateOnly? fecha = null)
    {
        var articulo = await ArticuloAsync("Articulo de " + nombre);
        var cliente = await ClienteAsync(nombre, "Monotributo", cuentaCorriente: true, limite: limite);
        return (cliente, await FacturaAsync(cliente, articulo.Id, cantidad, fecha));
    }

    private Task<ComprobanteDto> FacturaAsync(ClienteDto cliente, Guid articulo, decimal cantidad, DateOnly? fecha = null) =>
        ConfirmarAsync(new NuevoComprobanteDto("Factura", cliente.Id, [new(articulo, cantidad)], [], CondicionVenta: "CuentaCorriente", Fecha: fecha));

    private Task<CuentaCorrienteDto> CuentaAsync(ClienteDto cliente, string mas = "") => LeerAsync<CuentaCorrienteDto>($"/cuenta-corriente/clientes/{cliente.Id}{mas}");

    [Fact]
    public async Task Un_cobro_parcial_deja_el_resto_como_deuda_y_el_descuento_tambien_baja()
    {
        var (cliente, factura) = await DeudorAsync("Taller parcial");
        var partida = Assert.Single((await CuentaAsync(cliente)).Partidas);
        Assert.Equal((2420m, 0m, 2420m, "FB"), (partida.Total, partida.Pagado, partida.Deuda, partida.Tipo));
        Assert.Equal(factura.Fecha.AddDays(30), partida.Vencimiento);

        var recibo = await EnviarAsync<ReciboDto>("/recibos", new NuevoReciboDto(cliente.Id, [new("Comprobante", factura.Id, 1000, 20)],
            [new("Efectivo", 400), new("Retencion", 100, "IIBB", "0001"), new("Transferencia", 500, "Banco de prueba")], Cobrador: "Juan"));
        Assert.Equal((1000m, 20m, 0m), (recibo.Total, recibo.Descuento, recibo.ACuenta));
        Assert.StartsWith("R 0001-", recibo.NumeroCompleto);

        var cuenta = await CuentaAsync(cliente);
        Assert.Equal((1020m, 1400m), (cuenta.Partidas[0].Pagado, cuenta.Partidas[0].Deuda));
        Assert.Equal(1400m, cuenta.TotalDeuda);
        Assert.Equal(1400m, (await LeerAsync<SaldoClienteDto>($"/ventas/clientes/{cliente.Id}/saldo")).Saldo);

        await RechazaAsync("/recibos", new NuevoReciboDto(cliente.Id, [new("Comprobante", factura.Id, 1500)], [Efectivo(1500)]), "debe");
        await RechazaAsync("/recibos", new NuevoReciboDto(cliente.Id, [new("Comprobante", factura.Id, 500)], [Efectivo(400)]), "no alcanza");
    }

    [Fact]
    public async Task Lo_que_sobra_queda_a_cuenta_y_se_usa_despues_junto_con_una_nota_de_credito()
    {
        var articulo = await ArticuloAsync("Corona a cuenta");
        var cliente = await ClienteAsync("Taller a cuenta", "Monotributo", cuentaCorriente: true);
        var primera = await FacturaAsync(cliente, articulo.Id, 1);
        var recibo = await EnviarAsync<ReciboDto>("/recibos", new NuevoReciboDto(cliente.Id, [new("Comprobante", primera.Id, 2420)], [Efectivo(3000)]));
        Assert.Equal(580m, recibo.ACuenta);

        var segunda = await FacturaAsync(cliente, articulo.Id, 2);
        var nota = await ConfirmarAsync(new NuevoComprobanteDto("NotaCredito", cliente.Id, [new(articulo.Id, -1)], [], CondicionVenta: "CuentaCorriente"));
        var cuenta = await CuentaAsync(cliente);
        Assert.Equal([-580m, 4840m, -2420m], cuenta.Partidas.OrderBy(p => p.Origen == "Recibo" ? 0 : p.Deuda < 0 ? 2 : 1).Select(p => p.Deuda));

        // 4840 - 2420 (nota) - 580 (a cuenta) = 1840
        var segundo = await EnviarAsync<ReciboDto>("/recibos", new NuevoReciboDto(cliente.Id,
            [new("Comprobante", segunda.Id, 4840), new("Comprobante", nota.Id, -2420), new("Recibo", recibo.Id, -580)], [Efectivo(1840)]));
        Assert.Equal(3, segundo.Aplicaciones.Count);
        cuenta = await CuentaAsync(cliente);
        Assert.Empty(cuenta.Partidas);
        Assert.Equal(0m, cuenta.TotalDeuda);
        Assert.Equal(4, (await CuentaAsync(cliente, "?todas=true")).Partidas.Count);

        // El primero ya se usó: hay que anular antes el segundo.
        await RechazaAsync($"/recibos/{recibo.Id}/anular", new AnularDto("Error"), "anulá primero");
        await EnviarAsync<ReciboDto>($"/recibos/{segundo.Id}/anular", new AnularDto("Error"));
        Assert.Equal(1840m, (await CuentaAsync(cliente)).TotalDeuda);
    }

    [Fact]
    public async Task Una_factura_de_contado_se_paga_con_retencion_y_saldo_a_favor()
    {
        var articulo = await ArticuloAsync("Corona con saldo");
        var cliente = await ClienteAsync("Taller con saldo", "Monotributo", cuentaCorriente: true);
        await EnviarAsync<ReciboDto>("/recibos", new NuevoReciboDto(cliente.Id, [], [Efectivo(500)]));
        await EnviarAsync<ReciboDto>("/recibos", new NuevoReciboDto(cliente.Id, [], [Efectivo(700)]));
        var saldo = await LeerAsync<SaldoClienteDto>($"/ventas/clientes/{cliente.Id}/saldo");
        Assert.Equal((-1200m, 1200m), (saldo.Saldo, saldo.AFavor));

        NuevoComprobanteDto Contado(params NuevoPagoDto[] pagos) => new("Factura", cliente.Id, [new(articulo.Id, 1)], pagos);
        await RechazaAsync("/comprobantes", Contado(new("SaldoAFavor", 1300), Efectivo(1120)), "a favor");
        await RechazaAsync("/comprobantes", Contado(new("Retencion", 100, "Ingresos Brutos"), Efectivo(2320)), "certificado");
        var factura = await ConfirmarAsync(Contado(new("SaldoAFavor", 900), new("Retencion", 100, "Ingresos Brutos", "0001-77"), Efectivo(1420)));
        Assert.Equal("Contado", factura.CondicionVenta);

        // Usó todo el primero y 400 del segundo; la factura no queda como deuda.
        var cuenta = await CuentaAsync(cliente);
        Assert.Equal(-300m, Assert.Single(cuenta.Partidas).Deuda);
        Assert.Equal(300m, (await LeerAsync<SaldoClienteDto>($"/ventas/clientes/{cliente.Id}/saldo")).AFavor);
        var uso = (await LeerAsync<List<ReciboResumenDto>>($"/recibos?texto={cliente.Codigo}")).Single(r => r.Total == 0);
        var recibo = await LeerAsync<ReciboDto>($"/recibos/{uso.Id}");
        Assert.Equal([900m, -500m, -400m], recibo.Aplicaciones.Select(a => a.Importe));
        Assert.Contains(factura.NumeroCompleto, recibo.Observaciones);

        // En una cobranza el crédito se marca en la cuenta, y en una devolución no hay retenciones.
        await RechazaAsync("/recibos", new NuevoReciboDto(cliente.Id, [], [new("SaldoAFavor", 100)]), "marcá el crédito");
        await RechazaAsync("/comprobantes", new NuevoComprobanteDto("NotaCredito", cliente.Id, [new(articulo.Id, -1)], [new("Retencion", -2420, "Ingresos Brutos", "1")]), "devolución");
    }

    [Fact]
    public async Task Los_movimientos_llevan_debe_haber_y_saldo_con_saldo_inicial()
    {
        var hoy = DateOnly.FromDateTime(DateTime.Now);
        var articulo = await ArticuloAsync("Cadena movimientos");
        var cliente = await ClienteAsync("Taller movimientos", "Monotributo", cuentaCorriente: true);
        var vieja = await FacturaAsync(cliente, articulo.Id, 1, hoy.AddDays(-50));
        await FacturaAsync(cliente, articulo.Id, 2);
        await EnviarAsync<ReciboDto>("/recibos", new NuevoReciboDto(cliente.Id, [new("Comprobante", vieja.Id, 420)], [Efectivo(420)]));

        var m = await LeerAsync<MovimientosCuentaDto>($"/cuenta-corriente/clientes/{cliente.Id}/movimientos?desde={hoy:yyyy-MM-dd}");
        Assert.Equal((2420m, 4840m, 420m, 6840m), (m.SaldoInicial, m.TotalDebe, m.TotalHaber, m.SaldoFinal));
        Assert.Equal([7260m, 6840m], m.Movimientos.Select(x => x.Saldo));

        // Venció hace 20 días: entra en el tramo de 1 a 30.
        var deuda = Assert.Single(await LeerAsync<List<DeudaDto>>($"/cuenta-corriente/deudas?texto={cliente.Codigo}"));
        Assert.Equal((4840m, 2000m, 0m, 6840m, hoy), (deuda.PorVencer, deuda.Hasta30, deuda.Hasta60, deuda.Saldo, deuda.UltimoCobro));
    }

    [Fact]
    public async Task El_cheque_recibido_ocupa_limite_hasta_que_se_cobra_y_se_va_con_el_recibo_anulado()
    {
        var hoy = DateOnly.FromDateTime(DateTime.Now);
        var (cliente, factura) = await DeudorAsync("Taller cheque", limite: 3000);
        var recibo = await EnviarAsync<ReciboDto>("/recibos", new NuevoReciboDto(cliente.Id, [new("Comprobante", factura.Id, 2420)],
            [new("Cheque", 2420, "Banco de prueba", "123", Fecha: hoy.AddDays(30), Cheque: new DatosChequeDto("Centro", Titular: "Titular de prueba"))]));

        var cuenta = await CuentaAsync(cliente);
        Assert.Equal((0m, 2420m, 580m), (cuenta.TotalComprobantes, cuenta.TotalCheques, cuenta.Disponible));
        Assert.Equal("123", Assert.Single(cuenta.Cheques).Numero);

        await EnviarAsync<ReciboDto>($"/recibos/{recibo.Id}/anular", new AnularDto("Cheque mal cargado"));
        cuenta = await CuentaAsync(cliente);
        Assert.Equal((2420m, 0m), (cuenta.TotalComprobantes, cuenta.TotalCheques));
        await RechazaAsync($"/recibos/{recibo.Id}/anular", new AnularDto("Otra vez"), "ya está anulado");

        var filas = await LeerAsync<List<ReciboResumenDto>>($"/recibos?texto={cliente.Codigo}&anulados=true");
        Assert.True(Assert.Single(filas).Anulado);
        Assert.Equal(2420m, filas[0].Cheque);
    }

    [Fact]
    public async Task Cada_circuito_tiene_su_cuenta_y_en_gris_no_se_cobra()
    {
        var articulo = await ArticuloAsync("Manubrio circuitos");
        var cliente = await ClienteAsync("Taller circuitos", "Monotributo", cuentaCorriente: true);
        await FacturaAsync(cliente, articulo.Id, 1);
        var negro = await EnModoAsync("Negro");
        var gris = await EnModoAsync("Gris");
        await ConfirmarAsync(new NuevoComprobanteDto("Factura", cliente.Id, [new(articulo.Id, 2)], [], CondicionVenta: "CuentaCorriente"), negro);

        var ruta = $"/cuenta-corriente/clientes/{cliente.Id}";
        Assert.Equal(2420m, (await LeerAsync<CuentaCorrienteDto>(ruta)).TotalDeuda);
        Assert.Equal(4840m, (await LeerAsync<CuentaCorrienteDto>(ruta, negro)).TotalDeuda);
        Assert.Equal(7260m, (await LeerAsync<CuentaCorrienteDto>(ruta, gris)).TotalDeuda);
        await RechazaAsync("/recibos", new NuevoReciboDto(cliente.Id, [], [Efectivo(100)]), "gris", gris);
    }
}
