using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;
using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Contratos.Clientes;
using ErpRepuestos.Contratos.Compras;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Contratos.Inventario;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Domain.Ventas;

namespace ErpRepuestos.Tests;

/// <summary>Los campos y filtros de los maestros que salieron de comparar con el sistema anterior. Datos inventados.</summary>
public sealed class CamposMaestrosPruebas(BaseDeDatosDePrueba bd) : PruebasConApi(bd)
{
    private static GuardarClienteDto Datos(string razon) => new(null, razon, null, null, "ConsumidorFinal",
        "Calle Uno 100", "Ciudad Norte", "Provincia Uno", "1000", "11 0000-0000", null, "Publico", 0, 0, false, null, null);

    private Task TablaAsync(string tipo, string nombre) => EnviarAsync<ItemTablaDto>($"/tablas/{tipo}", new GuardarItemTablaDto(null, nombre, false));

    private async Task<List<string>> BuscarAsync(string filtro) =>
        (await LeerAsync<PaginaDto<ClienteResumenDto>>($"/clientes?{filtro}")).Items.Select(c => c.RazonSocial).ToList();

    [Fact]
    public async Task El_cliente_guarda_dni_zona_y_transporte_y_se_filtra_por_ellos()
    {
        await RechazaAsync("/clientes", Datos("Zona inventada") with { Zona = "No existe" }, "Tablas auxiliares");
        await TablaAsync("Zona", "Norte");
        await TablaAsync("Transporte", "Expreso Uno");
        var c = await EnviarAsync<ClienteDto>("/clientes", Datos("Taller Norte") with
        {
            Documento = "20.111.222", IngresosBrutos = "901-1", Zona = "Norte", Transporte = "Expreso Uno",
        });
        await EnviarAsync<ClienteDto>("/clientes", Datos("Taller Sur") with { Localidad = "Pueblo Sur", Provincia = "Provincia Dos" });

        Assert.Equal(("20.111.222", "901-1", "Norte", "Expreso Uno", (DateOnly?)null), (c.Documento, c.IngresosBrutos, c.Zona, c.Transporte, c.UltimaCompra));
        Assert.Equal(["Taller Norte"], await BuscarAsync("zona=Norte"));
        Assert.Equal(["Taller Sur"], await BuscarAsync("localidad=sur"));
        Assert.Equal(["Taller Sur"], await BuscarAsync("provincia=dos"));
        var lugares = await LeerAsync<LugaresClientesDto>("/clientes/lugares");
        Assert.Contains("Pueblo Sur", lugares.Localidades);

        // La última compra sale de los comprobantes del modo en que se está trabajando.
        var a = await ArticuloAsync("Espejo de maestro");
        await StockAsync(a.Id, 5);
        await ConfirmarAsync(new NuevoComprobanteDto("Factura", c.Id, [new NuevoItemDto(a.Id, 1)], [Efectivo(2420)]));
        Assert.Equal(DateOnly.FromDateTime(DateTime.Today), (await LeerAsync<ClienteDto>($"/clientes/{c.Id}")).UltimaCompra);
        Assert.Null((await LeerAsync<ClienteDto>($"/clientes/{c.Id}", await EnModoAsync("Negro"))).UltimaCompra);
    }

    [Fact]
    public async Task La_factura_propone_el_transporte_del_cliente()
    {
        await TablaAsync("Transporte", "Expreso Dos");
        var c = await EnviarAsync<ClienteDto>("/clientes", Datos("Cliente con transporte") with { Transporte = "Expreso Dos" });
        var api = new ClienteApi(Admin);
        var vm = new ClientesViewModel(api, puedeEditar: true, api);
        await vm.IniciarAsync();
        Assert.Contains("Expreso Dos", vm.Transportes);
        vm.FiltroRazonSocial.Texto = "Cliente con transporte";
        await vm.BuscarCommand.ExecuteAsync(null);
        for (var i = 0; i < 100 && vm.Ficha?.Id != c.Id; i++)
        {
            await Task.Delay(20, Ct);
        }

        Assert.Equal("Expreso Dos", vm.Transporte);
        vm.EditarCommand.Execute(null);
        vm.Documento = "30111222";
        await vm.GuardarCommand.ExecuteAsync(null);
        Assert.Null(vm.Error);
        Assert.Equal(("30111222", "Expreso Dos"), (vm.Ficha!.Documento, vm.Ficha.Transporte));

        vm.FiltroCodigo.Desde = "abc";
        await vm.BuscarCommand.ExecuteAsync(null);
        Assert.Contains("números", vm.Error);
        await vm.LimpiarFiltrosCommand.ExecuteAsync(null);
        Assert.Null(vm.Error);

        var factura = new FacturacionViewModel(api, new Sesion("admin", "Administrador", false, [RolesPredefinidos.Administrador], Permisos.Todos), ModoTrabajo.Blanco, TipoComprobante.Factura);
        await factura.IniciarAsync();
        Assert.NotEqual("Expreso Dos", factura.TransporteElegido);
        factura.CodigoCliente = c.Codigo;
        await factura.BuscarClientePorCodigoAsync();
        Assert.Equal("Expreso Dos", factura.TransporteElegido);
    }

    [Fact]
    public async Task Lo_que_falta_se_repone_hasta_el_optimo()
    {
        GuardarArticuloDto D(decimal minimo, decimal optimo, decimal maximo) =>
            new(null, "Filtro con óptimo", null, null, null, "Pesos", 100, 50, null, "General", null, null, null, minimo, null, StockOptimo: optimo, StockMaximo: maximo);
        await RechazaAsync("/articulos", D(5, 3, 0), "óptimo");
        await RechazaAsync("/articulos", D(5, 8, 7), "óptimo");
        var a = await EnviarAsync<ArticuloDto>("/articulos", D(5, 8, 10));
        async Task<decimal> SugeridoAsync() => (await LeerAsync<ArticuloCompraDto>($"/compras/articulos/codigo/{a.Codigo}")).Sugerido;

        await StockAsync(a.Id, 4);
        Assert.Equal(4, await SugeridoAsync()); // hay 4, no llega al mínimo de 5: hasta 8 faltan 4
        await StockAsync(a.Id, 1);
        Assert.Equal(0, await SugeridoAsync());
    }

    [Fact]
    public async Task La_consulta_de_stock_muestra_lo_que_viene_en_camino_otro_dia_y_la_ultima_compra()
    {
        var a = await ArticuloAsync("Manubrio de consulta", costo: 100);
        var ayer = DateOnly.FromDateTime(DateTime.Today.AddDays(-1));
        var deposito = (await LeerAsync<List<DepositoDto>>("/depositos"))[0].Id;
        await EnviarAsync<object>("/stock/ajustes", new NuevoAjusteStockDto(a.Id, deposito, "Ingreso", 6, "AjusteManual", null, ayer));
        var p = await EnviarAsync<ProveedorDto>("/proveedores", new GuardarProveedorDto(null, "Proveedor de consulta", null, null, "ConsumidorFinal"));
        await EnviarAsync<CompraDto>("/compras/comprobantes", new NuevaCompraDto("OrdenCompra", p.Id, [new NuevoItemCompraDto(a.Id, null, 20, 100)]));
        await EnviarAsync<CompraDto>("/compras/comprobantes", new NuevaCompraDto("Factura", p.Id, [new NuevoItemCompraDto(a.Id, null, 4, 150)], "A", 1, 77));

        async Task<StockArticuloDto> FilaAsync(string extra) =>
            (await LeerAsync<ConsultaStockDto>($"/stock?codigoDesde={a.Codigo}&codigoHasta={a.Codigo}{extra}")).Items.Single();
        var hoy = await FilaAsync("");
        Assert.Equal((10m, 20m, 100m, 1000m), (hoy.Stock, hoy.EnTransito, hoy.CostoUnitario, hoy.Valorizado));
        Assert.Equal(6, (await FilaAsync($"&fecha={ayer:yyyy-MM-dd}")).Stock);
        Assert.Equal(0, (await FilaAsync($"&fecha={ayer.AddDays(-1):yyyy-MM-dd}")).Stock);
        var pagado = await FilaAsync("&costo=UltimaCompra");
        Assert.Equal((150m, 1500m), (pagado.CostoUnitario, pagado.Valorizado));
    }

    [Fact]
    public async Task Articulos_se_filtran_por_destacados_y_solo_los_dados_de_baja()
    {
        var baja = await ArticuloAsync("Tuerca de filtro vieja");
        await ArticuloAsync("Tuerca de filtro nueva");
        await EnviarAsync<ArticuloDto>("/articulos", new GuardarArticuloDto(null, "Tuerca de filtro destacada", null, null, null, "Pesos", 1, 1, null, "General",
            null, null, null, 0, null, DestacadoWeb: true));
        await EnviarAsync<ArticuloDto>($"/articulos/{baja.Id}/baja", null);

        var vm = new ArticulosViewModel(new ClienteApi(Admin), puedeDatos: true, puedeUbicacion: true, puedePrecios: true, veCostos: true);
        await vm.IniciarAsync();
        async Task<List<string>> VerAsync()
        {
            vm.FiltroTexto.Texto = "tuerca filtro";
            await vm.ActualizarCommand.ExecuteAsync(null);
            return vm.Articulos.Select(a => a.Descripcion["Tuerca de filtro ".Length..]).Order().ToList();
        }

        Assert.Equal(["destacada", "nueva"], await VerAsync());
        vm.MostrarActivos = false;
        Assert.True(vm.MostrarInactivos);
        Assert.Equal(["vieja"], await VerAsync());
        vm.MostrarInactivos = false;
        Assert.True(vm.MostrarActivos);
        vm.SoloDestacados = true;
        Assert.Equal(["destacada"], await VerAsync());
    }
}
