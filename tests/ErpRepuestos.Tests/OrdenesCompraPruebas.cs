using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;
using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Contratos.Compras;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ErpRepuestos.Tests;

/// <summary>Generar la orden de compra, el precio de cada proveedor y la planilla de órdenes. Datos inventados.</summary>
public sealed class OrdenesCompraPruebas(BaseDeDatosDePrueba bd) : PruebasConApi(bd)
{
    private static readonly DateOnly Hoy = DateOnly.FromDateTime(DateTime.Today);

    private static readonly Sesion Sesion = new("admin", "Administrador", false, [RolesPredefinidos.Administrador], Permisos.Todos);

    private Task<ProveedorDto> ProveedorAsync(string razon, decimal bonificacion = 0) =>
        EnviarAsync<ProveedorDto>("/proveedores", new GuardarProveedorDto(null, razon, null, null, "ConsumidorFinal", Telefono: "341 555-0101", Bonificacion: bonificacion));

    private Task<ArticuloDto> ArticuloAsync(string descripcion, decimal minimo, params GuardarArticuloProveedorDto[] proveedores) =>
        EnviarAsync<ArticuloDto>("/articulos", new GuardarArticuloDto(null, descripcion, null, null, null, "Pesos", 100, 50, null, "General", null, null, null, minimo, null,
            StockOptimo: 20, StockMaximo: 30, Proveedores: proveedores));

    private Task<CompraDto> GrabarAsync(NuevaCompraDto datos, HttpClient? http = null) => EnviarAsync<CompraDto>("/compras/comprobantes", datos, http);

    private Task<List<ArticuloCompraDto>> DelProveedorAsync(ProveedorDto p, string filtro = "") =>
        LeerAsync<List<ArticuloCompraDto>>($"/compras/articulos/proveedor?proveedorId={p.Id}{filtro}");

    private Task<List<CompraResumenDto>> PlanillaAsync(string filtro) => LeerAsync<List<CompraResumenDto>>("/compras/comprobantes?tipo=OrdenCompra&" + filtro);

    [Fact]
    public async Task El_precio_es_el_mas_nuevo_entre_la_lista_del_proveedor_y_la_ultima_compra()
    {
        var p = await ProveedorAsync("Lista Uno");
        var otro = await ProveedorAsync("Lista Dos", bonificacion: 5);
        var a = await ArticuloAsync("Filtro con lista", 0, new(p.Id, "LU-1", 80), new(otro.Id, null, 2, "Dolares"));
        var ficha = await LeerAsync<ArticuloDto>($"/articulos/{a.Id}");
        Assert.All(ficha.Proveedores!, x => Assert.Equal(Hoy, x.VigenciaPrecio));

        var fila = Assert.Single(await DelProveedorAsync(p));
        Assert.Equal(("LU-1", 80m, "Pesos", Hoy), (fila.CodigoProveedor, fila.PrecioProveedor, fila.MonedaPrecioProveedor, fila.VigenciaPrecioProveedor));

        // Una compra vieja no le gana a la lista; una de hoy, sí.
        await GrabarAsync(new NuevaCompraDto("Factura", p.Id, [new(a.Id, null, 1, 60)], "A", 1, 9001) with { Fecha = Hoy.AddDays(-40) });
        Assert.Equal(80, (await DelProveedorAsync(p))[0].PrecioProveedor);
        await GrabarAsync(new NuevaCompraDto("Factura", p.Id, [new(a.Id, null, 1, 95)], "A", 1, 9002));
        Assert.Equal(95, (await DelProveedorAsync(p))[0].PrecioProveedor);

        var precios = await LeerAsync<PreciosArticuloDto>($"/compras/articulos/{a.Id}/precios?meses=4");
        Assert.Equal([("Lista Dos", 2m, "Dolares", 5m), ("Lista Uno", 95m, "Pesos", 0m), ("Costo de reposición", 100m, "Pesos", 0m)],
            precios.Precios.OrderBy(x => x.ProveedorId is null).ThenBy(x => x.Proveedor).Select(x => (x.Proveedor, x.Precio, x.Moneda, x.Bonificacion)));
        Assert.Equal(4, precios.Demanda.Count);
        Assert.All(precios.Demanda, d => Assert.Equal(0, d.Cantidad));
    }

    [Fact]
    public async Task La_lista_del_proveedor_se_filtra_campo_por_campo()
    {
        var p = await ProveedorAsync("Filtrado Uno");
        var a = await ArticuloAsync("Cubierta delantera 90", 5, new GuardarArticuloProveedorDto(p.Id, "C90"));
        var b = await ArticuloAsync("Camara trasera 100", 0, new GuardarArticuloProveedorDto(p.Id, null));
        await ArticuloAsync("Cubierta de otro", 0);
        await StockAsync(b.Id, 3);

        Assert.Equal(["Camara trasera 100", "Cubierta delantera 90"], (await DelProveedorAsync(p)).Select(x => x.Descripcion));
        Assert.Equal(a.Id, Assert.Single(await DelProveedorAsync(p, "&texto=90 cubi")).Id);
        Assert.Equal(a.Id, Assert.Single(await DelProveedorAsync(p, "&texto=c90")).Id);
        Assert.Equal(b.Id, Assert.Single(await DelProveedorAsync(p, $"&codigoDesde={b.Codigo}")).Id);
        Assert.Equal(a.Id, Assert.Single(await DelProveedorAsync(p, "&stock=BajoMinimo")).Id);
        Assert.Equal(a.Id, Assert.Single(await DelProveedorAsync(p, "&stock=SinStock")).Id);
        Assert.Empty(await DelProveedorAsync(p, $"&marca={Guid.NewGuid()}"));
    }

    [Fact]
    public async Task La_demanda_cuenta_lo_vendido_en_los_meses_completos_menos_lo_devuelto()
    {
        var a = await ArticuloAsync("Pastilla con demanda", 0);
        var cliente = await ClienteAsync("Cliente demanda");
        var mes = new DateOnly(Hoy.Year, Hoy.Month, 1).AddMonths(-1);
        var viejas = new List<Guid>();
        foreach (var (tipo, cantidad) in new[] { ("Factura", 5m), ("Factura", 3m), ("NotaCredito", -1m) })
        {
            viejas.Add((await ConfirmarAsync(new NuevoComprobanteDto(tipo, cliente.Id, [new NuevoItemDto(a.Id, cantidad, 100)], [new NuevoPagoDto("Efectivo", cantidad * 100)]))).Id);
        }

        await ConfirmarAsync(new NuevoComprobanteDto("Factura", cliente.Id, [new NuevoItemDto(a.Id, 9, 100)], [new NuevoPagoDto("Efectivo", 900)])); // la del mes en curso no entra
        await MoverFechaAsync(viejas, mes);

        var demanda = (await LeerAsync<PreciosArticuloDto>($"/compras/articulos/{a.Id}/precios")).Demanda;
        Assert.Equal([(0m, 0), (0m, 0), (7m, 2)], demanda.Select(d => (d.Cantidad, d.Facturas)));
        Assert.Equal((mes.Year, mes.Month), (demanda[^1].Anio, demanda[^1].Mes));
    }

    [Fact]
    public async Task Generar_sigue_los_pasos_y_confirmar_abre_la_orden_cargada()
    {
        var p = await ProveedorAsync("Generar Uno", bonificacion: 10);
        var otro = await ProveedorAsync("Generar Dos");
        var a = await ArticuloAsync("Manija generada", 0, new GuardarArticuloProveedorDto(p.Id, "MG-7", 50));
        var b = await ArticuloAsync("Zapata generada", 0, new GuardarArticuloProveedorDto(p.Id, null)); // sin precio: el costo
        var api = new ClienteApi(Admin);
        var ventana = new VentanaPrincipalViewModel(Sesion, api, api, api, api, apiVentas: api, apiCompras: api);
        ventana.AbrirCommand.Execute(Titulos.GenerarOrden);
        var vm = Assert.IsType<GenerarOrdenViewModel>(ventana.PestanaSeleccionada);
        string? foco = null;
        vm.FocoPedido += f => foco = f;

        await vm.ActualizarAsync();
        Assert.Contains("proveedor", vm.Error);

        // 1: proveedor por código. 2: Actualizar. 3: sus artículos.
        vm.Buscador.Codigo = p.Codigo;
        await vm.Buscador.BuscarCodigoAsync();
        Assert.Equal("Actualizar", foco);
        await vm.ActualizarAsync();
        Assert.Equal([("Manija generada", 50m, "MG-7"), ("Zapata generada", 100m, null)], vm.Filas.Select(f => (f.Dato.Descripcion, f.Precio!.Value, f.Dato.CodigoProveedor)));
        Assert.Equal("Lista", foco);

        // 4: doble clic abre los precios. 5: la cantidad y Enter. 6: queda en "Artículos a comprar".
        vm.Seleccionada = vm.Filas[0];
        await vm.AbrirPreciosAsync();
        Assert.Equal((true, "Cantidad", 0m), (vm.MostrarPrecios, foco, vm.CantidadAComprar));
        vm.AceptarCantidad();
        Assert.NotNull(vm.ErrorCantidad);
        vm.CantidadAComprar = 4;
        Assert.Equal(180, vm.Precios[0].Total);
        vm.AceptarCantidad();
        Assert.Equal((false, 180m, "Lista"), (vm.MostrarPrecios, vm.Total, foco));

        // Volver a abrirlo corrige la cantidad: no lo repite.
        await vm.AbrirPreciosAsync();
        Assert.Equal(4, vm.CantidadAComprar);
        vm.CantidadAComprar = 6;
        vm.AceptarCantidad();
        vm.Seleccionada = vm.Filas[1];
        await vm.AbrirPreciosAsync();
        vm.CantidadAComprar = 1;
        vm.AceptarCantidad();
        Assert.Equal((2, 270m + 90m), (vm.AComprar.Count, vm.Total));

        // Una orden, un proveedor.
        await vm.Buscador.ElegirAsync(new CuentaElegida(otro.Id, otro.Codigo, otro.RazonSocial, null));
        Assert.Contains("Generar Uno", vm.Error);
        Assert.Equal(p.Codigo, vm.Buscador.Codigo);

        vm.Confirmar();
        var orden = Assert.IsType<CompraViewModel>(ventana.PestanaSeleccionada);
        await HastaAsync(() => orden.CantidadArticulos == 2);
        Assert.Equal([(a.Codigo, 6m, 50m, 10m), (b.Codigo, 1m, 100m, 10m)], orden.Filas.Where(f => f.Cargado).Select(f => (f.Codigo, f.Cantidad!.Value, f.Precio!.Value, f.Bonificacion!.Value)));
        Assert.Equal((DateTime.Today.AddDays(2), 360m), (orden.FechaEntrega!.Value, orden.Totales.Neto));

        // Con una orden sin confirmar no se pisa lo cargado.
        ventana.PestanaSeleccionada = vm;
        vm.Confirmar();
        Assert.Contains("sin confirmar", vm.Error);
        Assert.Same(vm, ventana.PestanaSeleccionada);

        await orden.ConfirmarAsync();
        Assert.Null(orden.Error);
        Assert.Empty(vm.AComprar);
        Assert.StartsWith("OC", vm.Mensaje);
        Assert.Equal(7, (await DelProveedorAsync(p)).Sum(x => x.PorRecibir));
    }

    [Fact]
    public async Task Las_ordenes_se_hacen_en_blanco_y_la_mercaderia_puede_llegar_en_negro()
    {
        var p = await ProveedorAsync("Solo Blanco");
        var a = await ArticuloAsync("Leva solo blanco", 0, new GuardarArticuloProveedorDto(p.Id, null, 10));
        var negro = await EnModoAsync("Negro");
        await RechazaAsync("/compras/comprobantes", new NuevaCompraDto("OrdenCompra", p.Id, [new(a.Id, null, 5, 10)]), "modo blanco", negro);

        var orden = await GrabarAsync(new NuevaCompraDto("OrdenCompra", p.Id, [new(a.Id, null, 5, 10)]));
        await RechazaAsync($"/compras/comprobantes/{orden.Id}/anular", new AnularDto("No"), "modo blanco", negro);
        Assert.Single(await LeerAsync<List<CompraResumenDto>>($"/compras/comprobantes?tipo=OrdenCompra&proveedorId={p.Id}", negro));
        await GrabarAsync(new NuevaCompraDto("Factura", p.Id, [new(a.Id, null, 5, 10, ItemOrdenId: orden.Items[0].Id)], "B", 1, 9100), negro);
        Assert.Equal("Recibida", (await LeerAsync<CompraDto>($"/compras/comprobantes/{orden.Id}")).Estado);

        // En blanco no se ve la factura negra, y las órdenes no suman a la deuda.
        Assert.Empty(await LeerAsync<List<CompraResumenDto>>($"/compras/comprobantes?proveedorId={p.Id}"));
        Assert.Equal(0, (await LeerAsync<SaldoProveedorDto>($"/compras/proveedores/{p.Id}/saldo")).Saldo);
    }

    [Fact]
    public async Task La_planilla_filtra_por_cada_campo_y_muestra_lo_pendiente()
    {
        var p = await ProveedorAsync("Planilla Compra");
        var a = await ArticuloAsync("Tornillo planilla fino", 0, new GuardarArticuloProveedorDto(p.Id, null, 10));
        var b = await ArticuloAsync("Tuerca planilla", 0, new GuardarArticuloProveedorDto(p.Id, null, 30));
        var una = await GrabarAsync(new NuevaCompraDto("OrdenCompra", p.Id, [new(a.Id, null, 10, 10), new(b.Id, null, 10, 30)], Observaciones: "Retira el flete") with { Fecha = Hoy.AddDays(-9), FechaEntrega = Hoy });
        var dos = await GrabarAsync(new NuevaCompraDto("OrdenCompra", p.Id, [new(b.Id, null, 1, 100)]));
        await GrabarAsync(new NuevaCompraDto("Factura", p.Id, [new(b.Id, null, 10, 30, ItemOrdenId: una.Items[1].Id), new(b.Id, null, 1, 100, ItemOrdenId: dos.Items[0].Id)], "A", 1, 9200));

        var base_ = $"proveedorId={p.Id}";
        var fila = Assert.Single(await PlanillaAsync(base_ + "&pendientes=true"));
        Assert.Equal((484m, 121m, "Parcial", "341 555-0101", "Retira el flete"), (fila.TotalPesos, fila.PendientePesos, fila.Estado, fila.Telefono, fila.Observaciones));
        Assert.NotNull(fila.Deposito);
        async Task<Guid[]> Con(string filtro) => (await PlanillaAsync(base_ + "&" + filtro)).Select(x => x.Id).ToArray();
        Assert.Equal([dos.Id, una.Id], await Con(""));
        Assert.Equal([una.Id], await Con($"articulo={a.Codigo}"));
        Assert.Equal([una.Id], await Con("articulo=fino tornillo"));
        Assert.Empty(await Con("articulo=fino tuerca")); // tienen que estar en el mismo renglón
        Assert.Equal([una.Id], await Con($"hasta={Hoy.AddDays(-1):yyyy-MM-dd}"));
        Assert.Equal([una.Id], await Con($"desde={Hoy:yyyy-MM-dd}&hasta={Hoy:yyyy-MM-dd}&porEntrega=true"));
        Assert.Equal([dos.Id], await Con($"numeroDesde={Numero(dos)}&numeroHasta={Numero(dos)}"));
        Assert.Empty(await Con($"rubro={Guid.NewGuid()}"));
        Assert.Empty(await Con($"depositoId={Guid.NewGuid()}"));
        Assert.Empty(await Con("usuario=nadie con ese nombre"));
        Assert.Equal(2, (await Con("texto=planilla comp")).Length);

        var vm = new ComprasRecibidasViewModel(new ClienteApi(Admin), ordenes: true) { Texto = "Planilla Compra" };
        await vm.IniciarAsync();
        Assert.Equal((484m, 121m), (vm.Total, vm.TotalPendiente));
        vm.Facturadas = true;
        await vm.BuscarAsync();
        Assert.Equal(2, vm.Filas.Count);
        vm.Seleccionada = vm.Filas.Single(f => f.Id == una.Id);
        vm.FiltroMarca.Texto = "No existe";
        await vm.BuscarAsync();
        Assert.Contains("marca", vm.Error);
    }

    [Fact]
    public async Task En_negro_y_en_gris_avisa_que_las_ordenes_van_en_blanco()
    {
        foreach (var modo in new[] { "Negro", "Gris" })
        {
            var api = new ClienteApi(await EnModoAsync(modo));
            var ventana = new VentanaPrincipalViewModel(Sesion with { Modo = modo }, api, api, api, api, apiVentas: api, apiCompras: api);
            foreach (var titulo in new[] { Titulos.GenerarOrden, Titulos.OrdenCompra })
            {
                ventana.AbrirCommand.Execute(titulo);
                Assert.Contains("modo blanco", Assert.IsType<AvisoModoViewModel>(ventana.PestanaSeleccionada).Descripcion);
            }
        }
    }

    /// <summary>La API no deja grabar ventas con otra fecha.</summary>
    private async Task MoverFechaAsync(List<Guid> ventas, DateOnly fecha)
    {
        await using var alcance = Api.Fabrica.Services.CreateAsyncScope();
        await alcance.ServiceProvider.GetRequiredService<ErpDbContext>().Comprobantes.Where(c => ventas.Contains(c.Id))
            .ExecuteUpdateAsync(c => c.SetProperty(x => x.Fecha, fecha), Ct);
    }

    private static long Numero(CompraDto c) => long.Parse(c.NumeroCompleto.Split(' ', '-')[^1]);

    private static async Task HastaAsync(Func<bool> listo)
    {
        for (var i = 0; i < 100 && !listo(); i++)
        {
            await Task.Delay(50, Ct);
        }

        Assert.True(listo());
    }
}
