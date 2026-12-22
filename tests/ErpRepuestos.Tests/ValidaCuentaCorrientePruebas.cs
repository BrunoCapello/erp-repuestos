using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;
using ErpRepuestos.Contratos.Tesoreria;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Domain.Ventas;

namespace ErpRepuestos.Tests;

/// <summary>El límite de crédito se controla desde la nota de pedido y el remito. Cada artículo sale $ 2.420.</summary>
public sealed class ValidaCuentaCorrientePruebas(BaseDeDatosDePrueba bd) : PruebasConApi(bd)
{
    private static readonly Sesion Sesion = new("admin", "Administrador", false, [RolesPredefinidos.Administrador], Permisos.Todos);

    private ClienteApi Cliente => new(Admin);

    private async Task<FacturacionViewModel> PantallaAsync(TipoComprobante tipo, string cliente)
    {
        var vm = new FacturacionViewModel(Cliente, Sesion, ModoTrabajo.Blanco, tipo);
        await vm.IniciarAsync();
        vm.CodigoCliente = cliente;
        await vm.BuscarClientePorCodigoAsync();
        return vm;
    }

    [Theory]
    [InlineData("NotaPedido")]
    [InlineData("Remito")]
    public async Task No_se_graba_si_supera_el_limite_salvo_que_se_saque_la_tilde(string tipo)
    {
        var cliente = await ClienteAsync($"Taller al límite {tipo}", "Monotributo", cuentaCorriente: true, limite: 5000);
        var a = await ArticuloAsync($"Bujia límite {tipo}");
        await StockAsync(a.Id, 20);
        await ConfirmarAsync(new NuevoComprobanteDto("Factura", cliente.Id, [new(a.Id, 1)], [], CondicionVenta: "CuentaCorriente"));

        // Debe 2.420: dos más no entran (7.260), uno sí (4.840). Con ese pendiente ya no entra otro.
        var pasado = new NuevoComprobanteDto(tipo, cliente.Id, [new(a.Id, 2)], []);
        await RechazaAsync("/comprobantes", pasado, "límite de crédito");
        var uno = pasado with { Items = [new(a.Id, 1)] };
        Assert.True((await ConfirmarAsync(uno)).ValidaCuentaCorriente);
        await RechazaAsync("/comprobantes", uno, "en pedidos sin facturar");
        var igual = await ConfirmarAsync(pasado with { ValidaCuentaCorriente = false });
        Assert.False((await LeerAsync<ComprobanteDto>($"/comprobantes/{igual.Id}")).ValidaCuentaCorriente);
    }

    [Fact]
    public async Task Los_pedidos_sin_facturar_ocupan_limite_hasta_que_se_facturan_o_se_anulan()
    {
        var cliente = await ClienteAsync("Taller con pedidos", "Monotributo", cuentaCorriente: true, limite: 10_000);
        var a = await ArticuloAsync("Bujia con pedidos");
        await StockAsync(a.Id, 20);
        async Task ComprobarAsync(decimal saldo, decimal sinFacturar)
        {
            Assert.Equal(new SaldoClienteDto(saldo, 0, sinFacturar), await LeerAsync<SaldoClienteDto>($"/ventas/clientes/{cliente.Id}/saldo"));
            var cuenta = await LeerAsync<CuentaCorrienteDto>($"/cuenta-corriente/clientes/{cliente.Id}");
            Assert.Equal((saldo, sinFacturar, 10_000 - saldo - sinFacturar), (cuenta.TotalDeuda, cuenta.SinFacturar, cuenta.Disponible));
        }

        var np = await ConfirmarAsync(new NuevoComprobanteDto("NotaPedido", cliente.Id, [new(a.Id, 3)], []));
        await ComprobarAsync(0, 7260);
        var directa = new NuevoComprobanteDto("Factura", cliente.Id, [new(a.Id, 2)], [], CondicionVenta: "CuentaCorriente");
        await RechazaAsync("/comprobantes", directa, "en pedidos sin facturar");

        // Se facturan 2 de 3: pasan de pendiente a deuda y lo ocupado no cambia.
        await EnviarAsync<ComprobanteDto>($"/comprobantes/{np.Id}/nota-pedido", new EditarNotaPedidoDto([new(np.Items[0].Id, a.Id, 3, 3)]), put: true);
        var deNp = new NuevoItemDto(a.Id, 2, ItemOrigenId: np.Items[0].Id);
        await RechazaAsync("/comprobantes", directa with { Items = [deNp, new(a.Id, 2)] }, "límite de crédito"); // 4 + 1 pendiente
        await ConfirmarAsync(directa with { Items = [deNp] });
        await ComprobarAsync(4840, 2420);

        // Uno autorizado de más no frena la factura de los que ya estaban aceptados, y anulado libera el límite.
        var extra = await ConfirmarAsync(new NuevoComprobanteDto("NotaPedido", cliente.Id, [new(a.Id, 3)], [], ValidaCuentaCorriente: false));
        await ConfirmarAsync(directa with { Items = [deNp with { Cantidad = 1 }] });
        await ComprobarAsync(7260, 7260);
        await EnviarAsync<ComprobanteDto>($"/comprobantes/{extra.Id}/anular", new AnularDto("Prueba"));
        await ComprobarAsync(7260, 0);
    }

    [Fact]
    public async Task Sin_limite_cargado_no_se_controla()
    {
        var cliente = await ClienteAsync("Taller sin límite", "Monotributo", cuentaCorriente: true);
        var a = await ArticuloAsync("Bujia sin límite");
        Assert.Equal(242_000m, (await ConfirmarAsync(new NuevoComprobanteDto("NotaPedido", cliente.Id, [new(a.Id, 100)], []))).Total);
    }

    [Fact]
    public async Task En_la_planilla_se_controla_solo_si_el_pedido_crece()
    {
        var cliente = await ClienteAsync("Taller que agranda el pedido", "Monotributo", cuentaCorriente: true, limite: 5000);
        var a = await ArticuloAsync("Bujia planilla");
        await StockAsync(a.Id, 20);
        var np = await ConfirmarAsync(new NuevoComprobanteDto("NotaPedido", cliente.Id, [new(a.Id, 2)], []));
        var ruta = $"/comprobantes/{np.Id}/nota-pedido";
        EditarNotaPedidoDto Edicion(decimal cantidad, decimal preparado, bool? valida = null) =>
            new([new(np.Items[0].Id, a.Id, cantidad, preparado)], new(null, null, null, null, valida));

        await RechazaAsync(ruta, Edicion(3, 0), "límite de crédito", put: true);

        // Se factura 1 de los 2: ese ya es deuda y no se cuenta dos veces.
        await EnviarAsync<ComprobanteDto>(ruta, Edicion(2, 1), put: true);
        await ConfirmarAsync(new NuevoComprobanteDto("Factura", cliente.Id, [new(a.Id, 1, ItemOrigenId: np.Items[0].Id)], [], CondicionVenta: "CuentaCorriente"));
        await EnviarAsync<ComprobanteDto>(ruta, Edicion(2, 1, false), put: true);
        await EnviarAsync<ComprobanteDto>(ruta, Edicion(2, 1, true), put: true);

        // Con más deuda por otro lado, igual se puede cargar lo preparado; agrandarlo no.
        await ConfirmarAsync(new NuevoComprobanteDto("Factura", cliente.Id, [new(a.Id, 1)], [], CondicionVenta: "CuentaCorriente", ValidaCuentaCorriente: false));
        await EnviarAsync<ComprobanteDto>(ruta, Edicion(2, 2), put: true);
        await RechazaAsync(ruta, Edicion(3, 2), "límite de crédito", put: true);
        var grande = await EnviarAsync<ComprobanteDto>(ruta, Edicion(3, 2, false), put: true);
        Assert.Equal((7260m, false), (grande.Total, grande.ValidaCuentaCorriente));
    }

    [Fact]
    public async Task En_la_pantalla_la_tilde_viene_puesta_y_la_factura_hereda_la_del_pedido()
    {
        var cliente = await ClienteAsync("Taller autorizado", "Monotributo", cuentaCorriente: true, limite: 3000);
        var a = await ArticuloAsync("Bujia autorizada");
        await StockAsync(a.Id, 20);
        var vm = await PantallaAsync(TipoComprobante.NotaPedido, cliente.Codigo);
        Assert.True(vm.ValidaCuentaCorriente && vm.MuestraValidaCuenta && vm.PuedeValidarCuenta);
        vm.Renglones[0].Codigo = a.Codigo;
        await vm.BuscarArticuloAsync(vm.Renglones[0]);
        vm.Renglones[0].Cantidad = 2;
        await vm.ConfirmarAsync();
        Assert.Contains("límite de crédito", vm.Error);
        Assert.Equal(a.Codigo, vm.Renglones[0].Articulo?.Codigo); // no se pierde lo cargado

        vm.ValidaCuentaCorriente = false;
        await vm.ConfirmarAsync();
        Assert.Null(vm.Error);
        Assert.True(vm.ValidaCuentaCorriente); // el siguiente vuelve a controlar
        var np = vm.UltimoComprobante!;

        await EnviarAsync<ComprobanteDto>($"/comprobantes/{np.Id}/nota-pedido", new EditarNotaPedidoDto([new(np.Items[0].Id, a.Id, 2, 2)]), put: true);
        var fa = await PantallaAsync(TipoComprobante.Factura, cliente.Codigo);
        Assert.True(fa.PuedeValidarCuenta); // con cuenta corriente, la factura arranca en cuenta corriente
        fa.CondicionElegida = fa.Condiciones.First(c => c.Valor == CondicionVenta.Contado);
        Assert.False(fa.PuedeValidarCuenta); // de contado no hay nada que validar
        fa.CondicionElegida = fa.Condiciones.First(c => c.Valor == CondicionVenta.CuentaCorriente);
        Assert.True(fa.PuedeValidarCuenta);
        await fa.TraerPendientesAsync("NotaPedido");
        fa.Pendientes.Alternar(fa.Pendientes.Lineas[0]);
        fa.Pendientes.Aceptar();
        Assert.False(fa.ValidaCuentaCorriente);
        await fa.ConfirmarAsync();
        Assert.Null(fa.Error);
        Assert.Equal(4840m, fa.UltimoComprobante!.Total);
    }
}
