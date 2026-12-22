using System.Net.Http.Json;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;
using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Contratos.Tesoreria;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Seguridad;

namespace ErpRepuestos.Tests;

/// <summary>Los avisos de la pantalla de inicio.</summary>
public sealed class InicioPruebas(BaseDeDatosDePrueba bd) : PruebasConApi(bd)
{
    private static readonly DateOnly Hoy = DateOnly.FromDateTime(DateTime.Now);

    private Task<List<AvisoInicioDto>> AvisosAsync(HttpClient? http = null) => LeerAsync<List<AvisoInicioDto>>("/inicio", http);

    [Fact]
    public async Task Avisa_lo_vencido_y_lo_pendiente_segun_el_modo()
    {
        await EnviarAsync<CotizacionDto>("/cotizacion-dolar", new NuevaCotizacionDto(1500));
        var articulo = await ArticuloAsync("Bujia del tablero");
        await StockAsync(articulo.Id, 10);
        var cliente = await ClienteAsync("Cliente del tablero", "Monotributo", cuentaCorriente: true);
        await ConfirmarAsync(new NuevoComprobanteDto("Factura", cliente.Id, [new NuevoItemDto(articulo.Id, 1)], [new("CuentaCorriente", 2420)],
            FechaVencimiento: Hoy));
        await ConfirmarAsync(new NuevoComprobanteDto("NotaPedido", cliente.Id, [new NuevoItemDto(articulo.Id, 30)], []));
        await EnviarAsync<ReciboDto>("/recibos", new NuevoReciboDto(cliente.Id, [], [new("Cheque", 700, "Banco de prueba", "123", Fecha: Hoy)]));

        var avisos = (await AvisosAsync()).ToDictionary(a => a.Clave);
        Assert.Equal(1500, avisos["Cotizacion"].Importe);
        Assert.Equal(1, avisos["PedidosPendientes"].Cantidad);
        Assert.Equal(1, avisos["Faltantes"].Cantidad); // piden 30 y quedan 9
        Assert.Equal((1, 700m), (avisos["ChequesParaDepositar"].Cantidad, avisos["ChequesParaDepositar"].Importe));
        Assert.False(avisos.ContainsKey("DeudaVencida")); // vence hoy: todavía no está vencida
        Assert.Equal((1, 2420m), (avisos["DeudaPorVencer"].Cantidad, avisos["DeudaPorVencer"].Importe));
        Assert.False(avisos.ContainsKey("RemitosSinFacturar"));

        // En negro no se ve lo de las facturas.
        var negro = await AvisosAsync(await EnModoAsync("Negro"));
        Assert.DoesNotContain(negro, a => a.Clave is "PedidosPendientes" or "ChequesParaDepositar");
    }

    [Fact]
    public async Task Cada_usuario_ve_solo_lo_que_puede_abrir_y_la_tarjeta_lo_abre()
    {
        await EnviarAsync<CotizacionDto>("/cotizacion-dolar", new NuevaCotizacionDto(1510));
        var abiertas = new List<string>();
        var vm = new InicioViewModel(new ClienteApi(Admin), abiertas.Add);
        await vm.ActualizarAsync();
        var dolar = vm.Avisos.Single(a => a.Titulo == "Dólar");
        Assert.StartsWith("$ 1", dolar.Valor);
        dolar.Abrir.Execute(null);
        Assert.Equal([Titulos.Cotizacion], abiertas);

        // El rol Consulta no maneja pedidos ni cheques.
        var articulo = await ArticuloAsync("Bujia del aviso");
        await StockAsync(articulo.Id, 10);
        var cliente = await ClienteAsync("Cliente del aviso", "Monotributo", cuentaCorriente: true);
        await ConfirmarAsync(new NuevoComprobanteDto("NotaPedido", cliente.Id, [new NuevoItemDto(articulo.Id, 1)], []));
        await EnviarAsync<object>("/usuarios", new CrearUsuarioDto("miraavisos", "Mira avisos", RolesPredefinidos.Consulta, "1234", null));
        var consulta = await Api.ComoAsync("miraavisos", "1234");
        await consulta.PostAsJsonAsync("/auth/cambiar-clave", new { claveActual = "1234", claveNueva = "4321" }, Ct);
        consulta = await Api.ComoAsync("miraavisos", "4321");
        Assert.Contains(await AvisosAsync(), a => a.Clave == "PedidosPendientes");
        var suyos = await AvisosAsync(consulta);
        Assert.Contains(suyos, a => a.Clave == "Cotizacion");
        Assert.All(suyos, a => Assert.Contains(a.Clave, new[] { "Cotizacion", "DeudaVencida", "DeudaPorVencer" }));
    }
}
