using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;
using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Contratos.Inventario;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Infrastructure;
using ErpRepuestos.Infrastructure.Auditoria;
using ErpRepuestos.Infrastructure.Migracion;
using ErpRepuestos.Domain.Articulos;
using Microsoft.Extensions.DependencyInjection;

namespace ErpRepuestos.Tests;

/// <summary>Los artículos que no se trabajan: aparte, y fuera de todas las búsquedas.</summary>
public sealed class ArticulosInactivosPruebas(BaseDeDatosDePrueba bd) : PruebasConApi(bd)
{
    private readonly BaseDeDatosDePrueba bd = bd;

    [Fact]
    public async Task Se_pasan_varios_por_codigo_dejan_de_salir_y_se_reactivan()
    {
        var queda = await ArticuloAsync("Bieleta que se vende");
        var uno = await ArticuloAsync("Bieleta vieja uno");
        var dos = await ArticuloAsync("Bieleta vieja dos");
        await StockAsync(dos.Id, 4);
        var cliente = await ClienteAsync("Cliente de bieletas");

        var vm = new ArticulosInactivosViewModel(new ClienteApi(Admin), puedeEditar: true) { Busqueda = "bieleta" };
        vm.AbrirPasarCommand.Execute(null);
        vm.Codigos = $"{uno.Codigo}\totra columna\r\n{dos.Codigo}\r\n{uno.Codigo}\r\n99999999";
        await vm.RevisarCommand.ExecuteAsync(null);
        Assert.Equal([(dos.Codigo, 4m, false), (uno.Codigo, 0m, true)], vm.Revision.Select(r => (r.Dato.Codigo, r.Dato.Stock, r.Marcado)));
        Assert.Contains("1 tiene stock o está en un pedido: quedó sin tildar.", vm.TextoRevision);
        Assert.Contains("No existen: 99999999", vm.TextoRevision);
        Assert.Equal(3, await VistosAsync()); // revisar no cambia nada
        await vm.PasarCommand.ExecuteAsync(null);
        Assert.Equal((false, "1 artículo pasó a inactivos."), (vm.EnPasar, vm.Mensaje));
        Assert.Equal(2, await VistosAsync());

        vm.AbrirPasarCommand.Execute(null);
        await vm.CargarArchivoAsync($"\uFEFFCodigo;Descripcion;Proveedor\r\n{uno.Codigo};\"BIELETA 1,5\";X\r\n{dos.Codigo};BIELETA 2;Y\r\n");
        Assert.Contains("1 ya estaba inactivo", vm.TextoRevision);
        Assert.DoesNotContain("No existen", vm.TextoRevision);
        Assert.Single(vm.Revision).Marcado = true; // tiene stock, pero se lo quiere pasar igual
        await vm.PasarCommand.ExecuteAsync(null);

        // Solo queda el que se trabaja, en la venta, la compra, el stock y los artículos.
        Assert.Equal(1, await VistosAsync());
        vm.Busqueda = "bieleta";
        await vm.ActualizarCommand.ExecuteAsync(null);
        Assert.Equal([dos.Codigo, uno.Codigo], vm.Filas.OrderBy(f => f.Dato.Descripcion).Select(f => f.Dato.Codigo));
        Assert.Equal(4, vm.Filas.Single(f => f.Dato.Id == dos.Id).Dato.Stock);

        vm.Filas.Single(f => f.Dato.Id == uno.Id).Marcado = true;
        await vm.ReactivarCommand.ExecuteAsync(null);
        Assert.Equal("1 artículo reactivado.", vm.Mensaje);
        Assert.Equal(2, await VistosAsync());
        Assert.True((await LeerAsync<ArticuloDto>($"/articulos/{queda.Id}")).Activo);

        async Task<int> VistosAsync()
        {
            var venta = (await LeerAsync<BusquedaArticulosDto<ArticuloVentaDto>>($"/ventas/articulos?texto=bieleta&clienteId={cliente.Id}")).Articulos.Count;
            var elegir = (await LeerAsync<BusquedaArticulosDto<ArticuloResumenDto>>("/articulos/elegir?texto=bieleta")).Articulos.Count;
            var maestro = (await LeerAsync<Contratos.Configuracion.PaginaDto<ArticuloResumenDto>>("/articulos?texto=bieleta")).Total;
            Assert.Equal((venta, venta), (elegir, maestro));
            return venta;
        }
    }

    [Fact]
    public async Task En_articulos_se_inactiva_de_a_uno_y_hay_tres_listas()
    {
        var queda = await ArticuloAsync("Manija que queda");
        var sale = await ArticuloAsync("Manija que sale");
        var vm = new ArticulosViewModel(new ClienteApi(Admin), puedeDatos: true, puedeUbicacion: true, puedePrecios: true, veCostos: true);
        await vm.IniciarAsync();
        Assert.Equal([queda.Id, sale.Id], (await VerAsync(0)).Select(a => a.Id));

        await ElegirAsync(sale.Id);
        vm.EliminarCommand.Execute(null);
        Assert.True(vm.Confirmando);
        Assert.StartsWith("¿Inactivar ", vm.PreguntaEliminar);
        vm.NoEliminarCommand.Execute(null);
        Assert.Equal(2, vm.Articulos.Count);
        vm.EliminarCommand.Execute(null);
        await vm.ConfirmarCommand.ExecuteAsync(null);
        Assert.Equal(queda.Id, Assert.Single(vm.Articulos).Id);

        Assert.Equal(queda.Id, Assert.Single(await VerAsync(0)).Id);
        Assert.Equal([(queda.Id, true), (sale.Id, false)], (await VerAsync(2)).Select(a => (a.Id, a.Activo)));
        Assert.Equal(sale.Id, Assert.Single(await VerAsync(1)).Id);

        // Reactivado, deja de estar entre los inactivos.
        await ElegirAsync(sale.Id);
        await vm.ReactivarCommand.ExecuteAsync(null);
        Assert.Empty(vm.Articulos);
        Assert.Equal(2, (await VerAsync(0)).Count);

        async Task<List<ArticuloResumenDto>> VerAsync(int listado)
        {
            vm.Listado = ArticulosViewModel.Listados[listado];
            vm.FiltroTexto.Texto = "manija que";
            await Hasta(() => !vm.Ocupado);
            await vm.ActualizarCommand.ExecuteAsync(null);
            return vm.Articulos.OrderBy(a => a.Descripcion).ToList();
        }

        async Task ElegirAsync(Guid id)
        {
            vm.Seleccionado = vm.Articulos.Single(a => a.Id == id);
            await Hasta(() => vm.Ficha?.Id == id);
        }

        static async Task Hasta(Func<bool> listo)
        {
            for (var i = 0; i < 100 && !listo(); i++)
            {
                await Task.Delay(50);
            }

            Assert.True(listo());
        }
    }

    [Fact]
    public async Task Lo_que_ya_estaba_pedido_se_prepara_y_se_factura_pero_no_se_puede_agregar()
    {
        var a = await ArticuloAsync("Retén discontinuado");
        await StockAsync(a.Id, 5);
        var cliente = await ClienteAsync("Cliente del retén", "Monotributo", cuentaCorriente: true);
        var np = await ConfirmarAsync(new NuevoComprobanteDto("NotaPedido", cliente.Id, [new(a.Id, 2)], []));
        var pasa = await EnviarAsync<CambioActivosDto>("/articulos/activos", new CambiarActivosDto([a.Codigo], Activo: false));
        Assert.Equal(2, Assert.Single(pasa.Articulos).Pedido);

        await RechazaAsync("/comprobantes", new NuevoComprobanteDto("NotaPedido", cliente.Id, [new(a.Id, 1)], []), "baja");
        await EnviarAsync<ComprobanteDto>($"/comprobantes/{np.Id}/nota-pedido", new EditarNotaPedidoDto([new(np.Items[0].Id, a.Id, 2, 2)]), put: true);
        await RechazaAsync($"/comprobantes/{np.Id}/nota-pedido", new EditarNotaPedidoDto([new(np.Items[0].Id, a.Id, 2, 2), new(null, a.Id, 1, 0)]), "baja", put: true);
        var factura = await ConfirmarAsync(new NuevoComprobanteDto("Factura", cliente.Id, [new(a.Id, 2, ItemOrigenId: np.Items[0].Id)], [], CondicionVenta: "CuentaCorriente"));
        Assert.Equal(2, factura.Items[0].Cantidad);
    }

    [Fact]
    public async Task Volver_a_importar_del_sistema_anterior_no_los_reactiva()
    {
        var coleccion = new ServiceCollection();
        coleccion.AgregarInfraestructura(bd.CadenaConexion);
        coleccion.AddScoped<IUsuarioActual, UsuarioSistema>();
        await using var servicios = coleccion.BuildServiceProvider();
        var datos = new DatosOrigen([new ArticuloOrigen("880011", "Importado", "FRENOS", "MARCA UNO", Moneda.Pesos, 100, 50, 25, true, true, 0, 0, null, 40)], null);
        async Task<InformeMigracion> ImportarAsync()
        {
            await using var alcance = servicios.CreateAsyncScope();
            return await alcance.ServiceProvider.GetRequiredService<ServicioMigracion>().ImportarAsync(datos, new OpcionesMigracion(true, Simular: false), Ct);
        }

        await ImportarAsync();
        await EnviarAsync<CambioActivosDto>("/articulos/activos", new CambiarActivosDto(["880011"], Activo: false));
        Assert.Contains((await ImportarAsync()).Avisos, a => a.Contains("siguen inactivos", StringComparison.Ordinal));
        Assert.False((await LeerAsync<ArticuloDto>("/articulos/codigo/880011")).Activo);
    }
}
