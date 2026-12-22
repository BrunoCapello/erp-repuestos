using System.Net;
using System.Net.Http.Json;
using ErpRepuestos.Contratos.Clientes;
using ErpRepuestos.Contratos.Tesoreria;
using ErpRepuestos.Contratos.Ventas;

namespace ErpRepuestos.Tests;

/// <summary>Cheques, chequeras, cuentas bancarias y caja, con datos inventados.</summary>
public sealed class FondosPruebas(BaseDeDatosDePrueba bd) : PruebasConApi(bd)
{
    private static readonly DateOnly Hoy = DateOnly.FromDateTime(DateTime.Today);

    private Task<CuentaBancariaDto> CuentaAsync(string nombre, bool cheques = false) =>
        EnviarAsync<CuentaBancariaDto>("/cuentas-bancarias", new GuardarCuentaBancariaDto(nombre, "Banco de prueba", null, "123-" + nombre, null, "Pesos", null, cheques));

    /// <summary>Un cliente que pagó a cuenta con un cheque.</summary>
    private async Task<(ClienteDto Cliente, ChequeDto Cheque)> ChequeAsync(string cliente, string numero, DateOnly fecha, decimal importe = 1000)
    {
        var c = await ClienteAsync(cliente, "Monotributo", cuentaCorriente: true);
        await EnviarAsync<ReciboDto>("/recibos", new NuevoReciboDto(c.Id, [], [new("Cheque", importe, "Banco de prueba", numero, Fecha: fecha)]));
        return (c, Assert.Single(await LeerAsync<List<ChequeDto>>($"/cheques?estado=EnCartera&numero={numero}")));
    }

    private Task<MovimientosFondosDto> MovimientosAsync(Guid? cuenta) => LeerAsync<MovimientosFondosDto>("/fondos/movimientos" + (cuenta is null ? "" : $"?cuentaId={cuenta}"));

    [Fact]
    public async Task Un_cheque_se_modifica_se_deposita_rebota_y_vuelve_a_ser_deuda()
    {
        var cuenta = await CuentaAsync("Galicia prueba");
        var (cliente, cheque) = await ChequeAsync("Taller del cheque", "00000100", Hoy.AddDays(1));
        Assert.Equal(("EnCartera", true, Hoy.AddDays(1)), (cheque.Estado, cheque.Diferido, cheque.Datos.FechaClearing!.Value));
        Assert.StartsWith("R 0001-", cheque.Origen);

        await RechazaAsync("/cheques/depositar", new DepositarChequesDto([cheque.Id], cuenta.Id), "recién se puede depositar");
        cheque = await EnviarAsync<ChequeDto>($"/cheques/{cheque.Id}", new GuardarChequeDto("Banco de prueba", "00000101", Hoy, new(Titular: "Titular inventado")), put: true);
        Assert.Equal(("00000101", false, "Titular inventado"), (cheque.Numero, cheque.Diferido, cheque.Datos.Titular));

        await EnviarAsync<List<ChequeDto>>("/cheques/depositar", new DepositarChequesDto([cheque.Id], cuenta.Id));
        await RechazaAsync("/cheques/depositar", new DepositarChequesDto([cheque.Id], cuenta.Id), "ya no está en cartera");
        await RechazaAsync($"/cheques/{cheque.Id}", new GuardarChequeDto("Otro", "1", Hoy, new()), "en cartera", put: true);
        Assert.Equal(1000m, (await MovimientosAsync(cuenta.Id)).Saldo);

        await RechazaAsync($"/cheques/{cheque.Id}/rechazar", new RechazarChequeDto(""), "motivo");
        cheque = await EnviarAsync<ChequeDto>($"/cheques/{cheque.Id}/rechazar", new RechazarChequeDto("Sin fondos"));
        Assert.Equal(("Rechazado", "Galicia prueba"), (cheque.Estado, cheque.EntidadRechazo));
        Assert.Equal((2, 0m), ((await MovimientosAsync(cuenta.Id)).Movimientos.Count, (await MovimientosAsync(cuenta.Id)).Saldo));

        // Pagó 1.000 a cuenta con un cheque que rebotó: le quedan el crédito y la deuda.
        var partidas = (await LeerAsync<CuentaCorrienteDto>($"/cuenta-corriente/clientes/{cliente.Id}")).Partidas;
        Assert.Equal([-1000m, 1000m], partidas.Select(p => p.Deuda).Order());

        cheque = await EnviarAsync<ChequeDto>($"/cheques/{cheque.Id}/deshacer-rechazo", null);
        Assert.Equal("Depositado", cheque.Estado);
        cheque = await EnviarAsync<ChequeDto>($"/cheques/{cheque.Id}/cartera", null);
        Assert.Equal(("EnCartera", null), (cheque.Estado, cheque.Destino));
    }

    [Fact]
    public async Task La_cartera_se_filtra_y_cada_modo_ve_la_suya()
    {
        var (cliente, _) = await ChequeAsync("Motos filtradas", "777001", Hoy);
        await ChequeAsync("Motos filtradas dos", "777002", Hoy.AddDays(60));
        await EnviarAsync<ChequeDto>("/cheques", new NuevoChequeDto(cliente.Id, 500, Hoy.AddDays(-10), new("Banco viejo", "777003", Hoy, new(Electronico: true, CodigoElectronico: "ABC"))));

        async Task<string[]> Numeros(string filtro) => [.. (await LeerAsync<List<ChequeDto>>("/cheques?numero=777&" + filtro)).Select(c => c.Numero)];
        Assert.Equal(["777001", "777003", "777002"], await Numeros(""));
        Assert.Equal(["777003", "777002"], await Numeros("diferido=true"));
        Assert.Equal(["777003"], await Numeros("electronico=true"));
        Assert.Equal(["777003"], await Numeros("banco=viejo"));
        Assert.Equal(["777001", "777003"], await Numeros($"cliente={cliente.Codigo}"));
        Assert.Equal(["777002"], await Numeros($"desde={Hoy.AddDays(1):yyyy-MM-dd}"));
        Assert.Equal(["777003"], await Numeros($"porFecha=Ingreso&hasta={Hoy.AddDays(-1):yyyy-MM-dd}"));

        var negro = await EnModoAsync("Negro");
        Assert.Empty(await LeerAsync<List<ChequeDto>>("/cheques?numero=777", negro));
        var gris = await EnModoAsync("Gris");
        Assert.Equal(3, (await LeerAsync<List<ChequeDto>>("/cheques?numero=777", gris)).Count);
        await RechazaAsync("/cheques", new NuevoChequeDto(cliente.Id, 500, null, new("Banco", "9", Hoy, new())), "gris", gris);
    }

    [Fact]
    public async Task Chequera_y_cheque_propio_hasta_que_lo_debita_el_banco()
    {
        var sinCheques = await CuentaAsync("Caja de ahorro prueba");
        await RechazaAsync("/chequeras", new GuardarChequeraDto(sinCheques.Id, "1", 1, 50, false), "emita cheques");
        var cuenta = await CuentaAsync("Corriente prueba", cheques: true);
        await RechazaAsync("/cuentas-bancarias", new GuardarCuentaBancariaDto("corriente PRUEBA", "Banco", null, "1", null, "Pesos", null, false), "Ya hay una cuenta");

        var chequera = await EnviarAsync<ChequeraDto>("/chequeras", new GuardarChequeraDto(cuenta.Id, "1", 101, 103, false));
        Assert.Equal((3L, 101L), (chequera.Disponibles, chequera.Proximo));
        await RechazaAsync("/chequeras", new GuardarChequeraDto(cuenta.Id, "2", 103, 150, false), "otra chequera");

        NuevoChequePropioDto Nuevo(long numero, DateOnly fecha) => new(cuenta.Id, numero, 2500, fecha, "Alquiler de prueba");
        var cheque = await EnviarAsync<ChequePropioDto>("/cheques-propios", Nuevo(101, Hoy));
        var otro = await EnviarAsync<ChequePropioDto>("/cheques-propios", Nuevo(102, Hoy.AddDays(30)));
        await RechazaAsync("/cheques-propios", Nuevo(101, Hoy), "ya se usó");
        await RechazaAsync("/cheques-propios", Nuevo(500, Hoy), "ninguna chequera");
        Assert.Equal((1L, 103L), await ProximoAsync(cuenta.Id));

        Assert.Empty((await MovimientosAsync(cuenta.Id)).Movimientos); // pendiente: todavía no salió del banco
        await RechazaAsync($"/cheques-propios/{otro.Id}/debitar", new DebitarChequeDto(), "fecha del cheque");
        await EnviarAsync<ChequePropioDto>($"/cheques-propios/{cheque.Id}/debitar", new DebitarChequeDto());
        Assert.Equal(-2500m, (await MovimientosAsync(cuenta.Id)).Saldo);
        Assert.Equal("00000102", Assert.Single(await LeerAsync<List<ChequePropioDto>>($"/cheques-propios?cuentaId={cuenta.Id}")).Numero);
        Assert.Equal("00000101", Assert.Single(await LeerAsync<List<ChequePropioDto>>($"/cheques-propios?historicos=true&cuentaId={cuenta.Id}")).Numero);

        await EnviarAsync<ChequePropioDto>($"/cheques-propios/{otro.Id}/anular", new AnularDto("Mal escrito"));
        Assert.Empty(await LeerAsync<List<ChequePropioDto>>($"/cheques-propios?cuentaId={cuenta.Id}"));
        Assert.Equal((1L, 103L), await ProximoAsync(cuenta.Id)); // el número anulado no se reusa
    }

    private async Task<(long, long?)> ProximoAsync(Guid cuenta)
    {
        var c = (await LeerAsync<List<ChequeraDto>>("/chequeras")).Single(x => x.CuentaId == cuenta);
        return (c.Disponibles, c.Proximo);
    }

    [Fact]
    public async Task La_caja_y_el_banco_juntan_cobros_y_movimientos_a_mano()
    {
        var cuenta = await CuentaAsync("Mercado Pago prueba");
        var cajaAntes = await MovimientosAsync(null);
        var articulo = await ArticuloAsync("Espejo de caja");
        var cliente = await ClienteAsync("Cliente de caja", "Monotributo", cuentaCorriente: true);
        await ConfirmarAsync(new NuevoComprobanteDto("Factura", cliente.Id, [new(articulo.Id, 1)],
            [Efectivo(420), new("Dolares", 0, MontoDolares: 1, Cotizacion: 1000), new("Transferencia", 1000, "mercado pago PRUEBA", "op1")]));
        await EnviarAsync<ReciboDto>("/recibos", new NuevoReciboDto(cliente.Id, [], [Efectivo(80), new("Transferencia", 300, "Mercado Pago prueba")]));

        var caja = await MovimientosAsync(null);
        Assert.Equal((500m, 1m), (caja.Saldo - cajaAntes.Saldo, caja.SaldoDolares - cajaAntes.SaldoDolares));
        Assert.Equal(1300m, (await MovimientosAsync(cuenta.Id)).Saldo);

        await EnviarAsync<MovimientosFondosDto>("/fondos/movimientos", new NuevoMovimientoFondosDto("Deposito", cuenta.Id, null, 200));
        await EnviarAsync<MovimientosFondosDto>("/fondos/movimientos", new NuevoMovimientoFondosDto("Egreso", null, "Librería", 50));
        await RechazaAsync("/fondos/movimientos", new NuevoMovimientoFondosDto("Egreso", null, "", 50), "concepto");
        caja = await MovimientosAsync(null);
        Assert.Equal(250m, caja.Saldo - cajaAntes.Saldo);
        var banco = await MovimientosAsync(cuenta.Id);
        Assert.Equal(1500m, banco.Saldo);

        // Anular la mitad del banco anula también la de la caja.
        await EnviarAsync<bool>($"/fondos/movimientos/{banco.Movimientos.Single(m => m.Id is not null).Id}/anular", null);
        Assert.Equal(450m, (await MovimientosAsync(null)).Saldo - cajaAntes.Saldo);
        Assert.Equal(1300m, (await MovimientosAsync(cuenta.Id)).Saldo);

        var manana = await LeerAsync<MovimientosFondosDto>($"/fondos/movimientos?cuentaId={cuenta.Id}&desde={Hoy.AddDays(1):yyyy-MM-dd}");
        Assert.Equal((1300m, 0), (manana.SaldoInicial, manana.Movimientos.Count));
        Assert.Equal(HttpStatusCode.NotFound, (await Admin.PostAsJsonAsync($"/fondos/movimientos/{Guid.NewGuid()}/anular", new { }, Ct)).StatusCode);
    }
}
