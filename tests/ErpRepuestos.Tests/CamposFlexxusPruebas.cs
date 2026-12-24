using System.Net;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Domain.Ventas;

namespace ErpRepuestos.Tests;

/// <summary>
/// Los campos de la factura del sistema anterior: clase, cuentas, transporte, impuestos internos, garantía, código de
/// barras y campos dinámicos; y los filtros de la planilla de notas de pedido.
/// </summary>
public sealed class CamposFlexxusPruebas(BaseDeDatosDePrueba bd) : PruebasConApi(bd)
{
    private static readonly Sesion Sesion = new("admin", "Administrador", false, [RolesPredefinidos.Administrador], Permisos.Todos);

    [Fact]
    public void Los_impuestos_internos_van_sobre_el_neto_con_descuento_y_no_llevan_IVA()
    {
        var a = CalculadoraComprobante.Calcular(false, [new RenglonACalcular(1, 1000, 0, AlicuotaIva.General, 5)], 10);
        Assert.Equal((900m, 189m, 45m, 1134m), (a.Neto, a.Iva21, a.ImpuestosInternos, a.Total));
        Assert.Equal(100m, a.Descuento);

        var b = CalculadoraComprobante.Calcular(true, [new RenglonACalcular(1, 1210, 0, AlicuotaIva.General, 5)], 0);
        Assert.Equal((1000m, 210m, 50m, 1260m), (b.Neto, b.Iva21, b.ImpuestosInternos, b.Total));
    }

    [Fact]
    public async Task La_factura_guarda_todos_los_campos_y_suma_otras_cuentas()
    {
        var articulo = await ArticuloAsync("Bateria campos", impuestoInterno: 5, garantia: 6, codigoBarras: "7790001112223");
        var cliente = await ClienteAsync("Cliente campos");

        // El código de barras se lee en la misma celda que el código.
        var leido = await LeerAsync<ArticuloVentaDto>($"/ventas/articulos/codigo/7790001112223?clienteId={cliente.Id}");
        Assert.Equal((articulo.Id, 5m, 6), (leido.Id, leido.ImpuestoInterno, leido.GarantiaMeses));

        // $ 2.420 + $ 121 de otra cuenta + 5 % de impuestos internos sobre $ 2.000
        var factura = await ConfirmarAsync(new NuevoComprobanteDto("Factura", cliente.Id, [new(articulo.Id, 1)], [Efectivo(2641)],
            ClaseComprobante: "Bienes de cambio", CuentaContable: "Ventas", Transporte: "Propio",
            OtrasCuentas: [new("Fletes", 121)], CamposDinamicos: [new("Patente", "AB123CD"), new("Vacío", " ")]));
        var guardada = await LeerAsync<ComprobanteDto>($"/comprobantes/{factura.Id}");
        Assert.Equal((2641m, 2100m, 441m, 100m), (guardada.Total, guardada.Neto, guardada.Iva21, guardada.ImpuestosInternos));
        Assert.Equal(("Bienes de cambio", "Ventas", "Propio"), (guardada.ClaseComprobante, guardada.CuentaContable, guardada.Transporte));
        Assert.Equal(new OtraCuentaDto("Fletes", 121), Assert.Single(guardada.OtrasCuentas!));
        Assert.Equal(new CampoDinamicoDto("Patente", "AB123CD"), Assert.Single(guardada.CamposDinamicos!));
        Assert.Equal((5m, 6), (guardada.Items[0].ImpuestoInterno, guardada.Items[0].GarantiaMeses));

        await RechazaAsync("/comprobantes", new NuevoComprobanteDto("Factura", cliente.Id, [new(articulo.Id, 1)], [Efectivo(2520)],
            OtrasCuentas: [new("", 10)]), "otras cuentas");
    }

    [Fact]
    public async Task Las_tablas_auxiliares_tienen_una_sola_opcion_por_defecto_y_no_se_repiten()
    {
        var clases = await LeerAsync<List<ItemTablaDto>>("/tablas/ClaseComprobante");
        Assert.Equal("Bienes de cambio", Assert.Single(clases, c => c.PorDefecto).Nombre);

        var servicios = await EnviarAsync<ItemTablaDto>("/tablas/ClaseComprobante", new GuardarItemTablaDto("S", "Servicios", true));
        clases = await LeerAsync<List<ItemTablaDto>>("/tablas/ClaseComprobante");
        Assert.Equal("Servicios", Assert.Single(clases, c => c.PorDefecto).Nombre);
        await RechazaAsync("/tablas/ClaseComprobante", new GuardarItemTablaDto(null, "servicios", false), "Ya existe");

        await EnviarAsync<ItemTablaDto>($"/tablas/ClaseComprobante/{servicios.Id}/baja", null);
        Assert.DoesNotContain(await LeerAsync<List<ItemTablaDto>>("/tablas/ClaseComprobante"), c => c.Nombre == "Servicios");
        Assert.Contains(await LeerAsync<List<ItemTablaDto>>("/tablas/ClaseComprobante?inactivos=true"), c => c is { Nombre: "Servicios", PorDefecto: false });
    }

    [Fact]
    public async Task La_planilla_filtra_por_estado_y_entrega_y_suma_por_estado()
    {
        var articulo = await ArticuloAsync("Espejo sumario");
        var cliente = await ClienteAsync("Taller sumario", "Monotributo", cuentaCorriente: true);
        var hoy = DateOnly.FromDateTime(DateTime.Now);
        Task<ComprobanteDto> Pedido(decimal cantidad, int? diasEntrega = null) => ConfirmarAsync(new NuevoComprobanteDto("NotaPedido", cliente.Id,
            [new(articulo.Id, cantidad)], [], FechaEntrega: diasEntrega is { } d ? hoy.AddDays(d) : null, Prioridad: diasEntrega is null ? null : 1));

        var sinEmpezar = await Pedido(1, 3);
        var enProceso = await Pedido(2);
        var anulado = await Pedido(3);
        await EnviarAsync<ComprobanteDto>($"/comprobantes/{enProceso.Id}/nota-pedido", new EditarNotaPedidoDto(
            [new(enProceso.Items[0].Id, null, 2, 1)], new CabeceraNotaPedidoDto(hoy.AddDays(10), 2, "Propio", "Avisar por teléfono")), put: true);
        await EnviarAsync<ComprobanteDto>($"/comprobantes/{anulado.Id}/anular", null);

        var planilla = await LeerAsync<PlanillaPedidosDto>("/comprobantes/notas-pedido?texto=Taller sumario");
        Assert.Equal(2, planilla.Total); // sin las anuladas ni las finalizadas
        Assert.Equal([new TotalEstadoDto("SinEmpezar", 1, 2420), new TotalEstadoDto("EnProceso", 1, 4840)], planilla.Sumario);
        await EnviarAsync<ComprobanteDto>($"/comprobantes/{enProceso.Id}/nota-pedido", new EditarNotaPedidoDto([new(enProceso.Items[0].Id, null, 2, 2)]), put: true);
        planilla = await LeerAsync<PlanillaPedidosDto>("/comprobantes/notas-pedido?texto=Taller sumario&sinEmpezar=false");
        Assert.Equal([new TotalEstadoDto("Preparado", 1, 4840)], planilla.Sumario);
        planilla = await LeerAsync<PlanillaPedidosDto>("/comprobantes/notas-pedido?texto=Taller sumario&preparados=false"); // tiene su propio filtro
        Assert.Equal([new TotalEstadoDto("SinEmpezar", 1, 2420)], planilla.Sumario);

        planilla = await LeerAsync<PlanillaPedidosDto>("/comprobantes/notas-pedido?texto=Taller sumario&sinEmpezar=false&enProceso=false&preparados=false&anulados=true");
        Assert.Equal(anulado.Id, Assert.Single(planilla.Items).Id);

        planilla = await LeerAsync<PlanillaPedidosDto>($"/comprobantes/notas-pedido?texto=Taller sumario&porEntrega=true&hasta={hoy.AddDays(5):yyyy-MM-dd}");
        var fila = Assert.Single(planilla.Items);
        Assert.Equal((sinEmpezar.Id, 1, hoy.AddDays(3)), (fila.Id, fila.Prioridad, fila.FechaEntrega));

        var leido = await LeerAsync<ComprobanteDto>($"/comprobantes/{enProceso.Id}");
        Assert.Equal((hoy.AddDays(10), 2, "Propio", "Avisar por teléfono"), (leido.FechaEntrega, leido.Prioridad, leido.Transporte, leido.Observaciones));
    }

    [Fact]
    public async Task La_pantalla_trae_las_opciones_por_defecto_y_da_el_mismo_total_que_la_API()
    {
        await EnviarAsync<ItemTablaDto>("/tablas/CampoDinamico", new GuardarItemTablaDto(null, "Orden de trabajo", false));
        var articulo = await ArticuloAsync("Bobina pantalla campos", impuestoInterno: 3.5m);
        var cliente = await ClienteAsync("Cliente pantalla campos");
        var vm = new FacturacionViewModel(new ClienteApi(Admin), Sesion, ModoTrabajo.Blanco, TipoComprobante.Factura);
        await vm.IniciarAsync();
        Assert.Equal(("Ventas", "Propio"), (vm.CuentaElegida, vm.TransporteElegido));
        vm.Buscador.Texto = cliente.Codigo;
        await vm.Buscador.BuscarAsync();
        vm.Renglones[0].Codigo = articulo.Codigo;
        await vm.BuscarArticuloAsync(vm.Renglones[0]);
        vm.Renglones[0].Cantidad = 3;
        vm.DescuentoPorcentaje = 7;
        vm.AgregarCuenta();
        vm.OtrasCuentas[0].Cuenta = "Ventas";
        vm.OtrasCuentas[0].Importe = 333.33m;
        vm.CamposDinamicos.Single(c => c.Nombre == "Orden de trabajo").Valor = "OT-15";

        await vm.ConfirmarAsync();
        vm.Medios.Completar(vm.Medios.Primero(MedioPago.Efectivo));
        var total = vm.Total;
        await vm.CerrarComprobanteAsync();

        Assert.Null(vm.Error);
        Assert.Equal(total, vm.UltimoComprobante!.Total);
        Assert.True(vm.UltimoComprobante.ImpuestosInternos > 0);
        Assert.Equal("OT-15", Assert.Single(vm.UltimoComprobante.CamposDinamicos!).Valor);
        Assert.Empty(vm.OtrasCuentas);
        Assert.Equal("Ventas", vm.CuentaElegida); // el comprobante siguiente arranca con las opciones por defecto
        Assert.Equal(HttpStatusCode.OK, (await Admin.GetAsync("/comprobantes", Ct)).StatusCode);
    }
}
