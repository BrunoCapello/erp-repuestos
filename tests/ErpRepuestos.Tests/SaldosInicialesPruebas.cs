using ErpRepuestos.Contratos.Clientes;
using ErpRepuestos.Contratos.Compras;
using ErpRepuestos.Contratos.Tesoreria;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Ventas;
using ErpRepuestos.Infrastructure;
using ErpRepuestos.Infrastructure.Auditoria;
using ErpRepuestos.Infrastructure.Migracion;
using ErpRepuestos.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ErpRepuestos.Tests;

/// <summary>Los saldos y los cheques en cartera que vienen del sistema anterior, con datos inventados.</summary>
public sealed class SaldosInicialesPruebas(BaseDeDatosDePrueba bd) : PruebasConApi(bd)
{
    private readonly BaseDeDatosDePrueba bd = bd;

    private static readonly DateOnly Ayer = DateOnly.FromDateTime(DateTime.Today).AddDays(-1);

    private static PartidaOrigen Debe(string codigo, string tipo, long numero, decimal pendiente, bool proveedor = false) =>
        new(proveedor, codigo, tipo, 500_000_000 + numero, Ayer.AddDays(-40), Ayer.AddDays(-10), pendiente);

    private static ChequeOrigen Cheque(string codigo, string numero, decimal importe, string cliente) =>
        new(codigo, numero, importe, Ayer, null, cliente, false, "123", "901", "BANCO INVENTADO", "7", "PUERTO", "123", false, true, "Quien firma", false, null, Ayer);

    /// <summary>Los circuitos se importan enteros: cada prueba usa el suyo para no pisarse.</summary>
    private async Task<InformeSaldos> ImportarAsync(Circuito circuito, PartidaOrigen[] partidas, ChequeOrigen[]? cheques = null, bool simular = false)
    {
        var coleccion = new ServiceCollection();
        coleccion.AgregarInfraestructura(bd.CadenaConexion);
        coleccion.AddScoped<IUsuarioActual, UsuarioSistema>();
        await using var servicios = coleccion.BuildServiceProvider();
        await using var alcance = servicios.CreateAsyncScope();
        return await alcance.ServiceProvider.GetRequiredService<ServicioMigracionSaldos>().ImportarAsync([new(circuito, partidas, cheques ?? [])], simular, Ct);
    }

    private Task<CuentaCorrienteDto> CuentaAsync(ClienteDto c, HttpClient? http = null) => LeerAsync<CuentaCorrienteDto>($"/cuenta-corriente/clientes/{c.Id}", http);

    private Task<ClienteDto> DeudorAsync(string nombre) => ClienteAsync(nombre, "Monotributo", cuentaCorriente: true);

    [Fact]
    public async Task Los_saldos_de_clientes_se_cobran_como_cualquier_comprobante_y_se_puede_repetir()
    {
        var c = await DeudorAsync("Taller con saldo viejo");
        PartidaOrigen[] partidas = [Debe(c.Codigo, "FA", 1, 1000), Debe(c.Codigo, "CI", 2, -200), Debe(c.Codigo, "FA", 3, 50), Debe("no existe", "FA", 4, 10)];
        ChequeOrigen[] cheques = [Cheque("77", "90100700004321", 300, c.Codigo)];

        var simulado = await ImportarAsync(Circuito.Blanco, partidas, cheques, simular: true);
        Assert.Equal((3, 1, 1), (simulado.Nuevos, simulado.ChequesNuevos, simulado.Avisos.Count));
        Assert.Empty((await CuentaAsync(c)).Partidas);

        var informe = await ImportarAsync(Circuito.Blanco, partidas, cheques);
        var totales = Assert.Single(informe.Circuitos);
        Assert.Equal((4, 1060m, -200m, 1, 300m), (totales.ComprobantesClientes, totales.DebenClientes, totales.AFavorClientes, totales.Cheques, totales.TotalCheques));
        var cuenta = await CuentaAsync(c);
        Assert.Equal((850m, 300m, 1150m), (cuenta.TotalComprobantes, cuenta.TotalCheques, cuenta.TotalDeuda));
        var factura = cuenta.Partidas.Single(p => p.Deuda == 1000);
        Assert.Equal(("SaldoInicial", "FA", "0005-00000001", Ayer.AddDays(-10)), (factura.Origen, factura.Tipo, factura.Numero, factura.Vencimiento));
        Assert.Equal(850, (await LeerAsync<MovimientosCuentaDto>($"/cuenta-corriente/clientes/{c.Id}/movimientos")).SaldoFinal);
        Assert.Equal("00004321", Assert.Single(cuenta.Cheques).Numero);

        // Una parte de la factura, usando el crédito.
        var credito = cuenta.Partidas.Single(p => p.Deuda == -200);
        var recibo = await EnviarAsync<ReciboDto>("/recibos", new NuevoReciboDto(c.Id,
            [new("SaldoInicial", factura.Id, 600), new("SaldoInicial", credito.Id, -200)], [Efectivo(400)]));
        Assert.Contains(recibo.Aplicaciones, a => a.Comprobante.Contains("0005-00000001", StringComparison.Ordinal));
        Assert.Equal(450, (await CuentaAsync(c)).TotalComprobantes);
        await RechazaAsync("/recibos", new NuevoReciboDto(c.Id, [new("SaldoInicial", factura.Id, 401)], [Efectivo(401)]), "debe");

        // Otra copia: la factura cobrada acá no se toca, la 3 se saldó allá, aparece una nueva y el cheque ya salió.
        var otra = await ImportarAsync(Circuito.Blanco, [Debe(c.Codigo, "FA", 1, 900), Debe(c.Codigo, "CI", 2, -200), Debe(c.Codigo, "FA", 5, 70)]);
        Assert.Equal((1, 0, 2, 1, 1, 1), (otra.Nuevos, otra.Actualizados, otra.SinCambios, otra.Quitados, otra.ChequesQuitados, otra.Avisos.Count));
        cuenta = await CuentaAsync(c);
        Assert.Equal([70m, 400m], cuenta.Partidas.Select(p => p.Deuda).Order());
        Assert.Empty(cuenta.Cheques);

        // Lo que no tiene pagos sí se corrige.
        Assert.Equal(1, (await ImportarAsync(Circuito.Blanco, [Debe(c.Codigo, "FA", 1, 1000), Debe(c.Codigo, "CI", 2, -200), Debe(c.Codigo, "FA", 5, 60)])).Actualizados);
        Assert.Equal(460, (await CuentaAsync(c)).TotalComprobantes);

        // Anular el recibo devuelve la deuda.
        await EnviarAsync<ReciboDto>($"/recibos/{recibo.Id}/anular", new AnularDto("Error"));
        Assert.Equal(860, (await CuentaAsync(c)).TotalComprobantes);
    }

    [Fact]
    public async Task Los_del_negro_se_ven_solo_en_negro_y_sirven_para_proveedores()
    {
        var c = await DeudorAsync("Taller en negro");
        var p = await EnviarAsync<ProveedorDto>("/proveedores", new GuardarProveedorDto(null, "Proveedor con saldo viejo", null, null, "ConsumidorFinal"));
        await ImportarAsync(Circuito.Negro, [Debe(c.Codigo, "FB", 1, 500), Debe(p.Codigo, "FB", 1, 800, proveedor: true), Debe(p.Codigo, "CI", 2, -100, proveedor: true)],
            [Cheque("1", "5555", 250, c.Codigo)]);
        Assert.Equal(0, (await CuentaAsync(c)).TotalDeuda);

        using var negro = await EnModoAsync("Negro");
        var cuenta = await CuentaAsync(c, negro);
        Assert.Equal(("Presupuesto (saldo inicial)", 750m), (Assert.Single(cuenta.Partidas).Nombre, cuenta.TotalDeuda));

        var debemos = (await LeerAsync<CuentaCorrienteDto>($"/compras/cuentas/{p.Id}", negro)).Partidas;
        Assert.Equal([-100m, 800m], debemos.Select(x => x.Deuda).Order());
        var cheque = Assert.Single(cuenta.Cheques);
        var pago = await EnviarAsync<ReciboDto>("/compras/pagos", new NuevoReciboDto(p.Id, [.. debemos.Select(x => new AplicacionDto(x.Origen, x.Id, x.Deuda))],
            [new NuevoPagoDto("Efectivo", 700)]), negro);
        Assert.Equal((700m, 0m), (pago.Total, pago.ACuenta));
        Assert.Empty((await LeerAsync<CuentaCorrienteDto>($"/compras/cuentas/{p.Id}", negro)).Partidas);

        // Lo pagado acá no se borra aunque ya no venga, y el cheque no se repite si todavía viene.
        Assert.Equal((0, 1), (await ImportarAsync(Circuito.Negro, [], [Cheque("1", "5555", 250, c.Codigo)])) is var i ? (i.ChequesNuevos, i.ChequesYaCargados) : default);
        Assert.Equal(cheque.Id, Assert.Single((await CuentaAsync(c, negro)).Cheques).Id);
        Assert.Equal(0, (await CuentaAsync(c, negro)).TotalComprobantes);
    }
}
