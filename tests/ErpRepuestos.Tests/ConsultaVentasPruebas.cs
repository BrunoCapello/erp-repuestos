using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Domain.Ventas;

namespace ErpRepuestos.Tests;

/// <summary>Consulta de ventas, comprobantes emitidos, anulación con motivo y notas de crédito y débito desde la factura.</summary>
public sealed class ConsultaVentasPruebas(BaseDeDatosDePrueba bd) : PruebasConApi(bd)
{
    private static readonly Sesion Sesion = new("admin", "Administrador", false, [RolesPredefinidos.Administrador], Permisos.Todos);

    [Fact]
    public async Task La_consulta_suma_lo_vendido_y_resta_las_notas_de_credito()
    {
        var articulo = await ArticuloAsync("Faro consulta");
        var cliente = await ClienteAsync("Cliente consulta");
        await ConfirmarAsync(new NuevoComprobanteDto("Factura", cliente.Id, [new(articulo.Id, 3)], [Efectivo(7260)]));
        await ConfirmarAsync(new NuevoComprobanteDto("NotaCredito", cliente.Id, [new(articulo.Id, -1)], [Efectivo(-2420)]));

        var r = await LeerAsync<ConsultaVentasDto>($"/ventas/consulta?codigoCliente={cliente.Codigo}");
        Assert.Equal((2, 4000m, 840m, 4840m), (r.Cantidad, r.Neto, r.Iva21, r.Total));
        var fila = Assert.Single(r.PorArticulo);
        Assert.Equal((articulo.Codigo, 2m, 4000m, 4840m), (fila.Codigo, fila.Cantidad, fila.Neto, fila.Total));
        Assert.Equal(4840m, Assert.Single(r.PorCliente).Total);
        Assert.Equal(("Efectivo", 4840m), (Assert.Single(r.PorMedio).Nombre, r.PorMedio[0].Total));

        // Con otra fecha no aparece.
        var ayer = DateOnly.FromDateTime(DateTime.Now).AddDays(-2);
        Assert.Equal(0, (await LeerAsync<ConsultaVentasDto>($"/ventas/consulta?codigoCliente={cliente.Codigo}&hasta={ayer:yyyy-MM-dd}")).Cantidad);
    }

    [Fact]
    public async Task Cada_modo_ve_lo_suyo_y_gris_ve_todo()
    {
        var articulo = await ArticuloAsync("Optica modos");
        var cliente = await ClienteAsync("Cliente modos");
        var negro = await EnModoAsync("Negro");
        var gris = await EnModoAsync("Gris");
        await ConfirmarAsync(new NuevoComprobanteDto("Factura", cliente.Id, [new(articulo.Id, 1)], [Efectivo(2420)]));
        await ConfirmarAsync(new NuevoComprobanteDto("Factura", cliente.Id, [new(articulo.Id, 2)], [Efectivo(4840)]), negro);

        var ruta = $"/ventas/consulta?codigoCliente={cliente.Codigo}";
        Assert.Equal(2420m, (await LeerAsync<ConsultaVentasDto>(ruta)).Total);
        Assert.Equal(4840m, (await LeerAsync<ConsultaVentasDto>(ruta, negro)).Total);
        Assert.Equal(7260m, (await LeerAsync<ConsultaVentasDto>(ruta, gris)).Total);
        // Pedir lo del otro circuito desde blanco no lo muestra.
        Assert.Equal(0m, (await LeerAsync<ConsultaVentasDto>(ruta + "&circuito=Negro")).Total);
    }

    [Fact]
    public async Task Anular_guarda_quien_y_por_que_y_no_se_repite()
    {
        var articulo = await ArticuloAsync("Casco anulado");
        var cliente = await ClienteAsync("Taller anulado", "Monotributo", cuentaCorriente: true);
        var remito = await ConfirmarAsync(new NuevoComprobanteDto("Remito", cliente.Id, [new(articulo.Id, 2)], []));

        var buscar = $"/comprobantes?texto={cliente.Codigo}&sinFacturar=true";
        Assert.True(Assert.Single((await LeerAsync<PaginaDto<ComprobanteResumenDto>>(buscar)).Items).SinFacturar);

        var anulado = await EnviarAsync<ComprobanteDto>($"/comprobantes/{remito.Id}/anular", new AnularDto("Cargado dos veces"));
        Assert.True(anulado.Anulado);
        Assert.Equal(("Cargado dos veces", "admin"), (anulado.MotivoAnulacion, anulado.AnuladoPor));
        await RechazaAsync($"/comprobantes/{remito.Id}/anular", new AnularDto("Otra vez"), "anulado");
        Assert.Empty((await LeerAsync<PaginaDto<ComprobanteResumenDto>>(buscar)).Items);
    }

    [Fact]
    public async Task La_nota_de_credito_trae_la_factura_en_negativo_con_los_precios_de_esa_venta()
    {
        var articulo = await ArticuloAsync("Piston devuelto");
        var cliente = await ClienteAsync("Cliente devolucion");
        var factura = await ConfirmarAsync(new NuevoComprobanteDto("Factura", cliente.Id,
            [new(articulo.Id, 3, 2000, 10)], [Efectivo(5400)]));

        var api = new ClienteApi(Admin);
        var vm = new VentanaPrincipalViewModel(Sesion, api, api, api, api, apiVentas: api);
        vm.Modulos[0].Grupos.Single(g => g.Titulo == "Facturas").Opciones.Single(o => o.Titulo == Titulos.ComprobantesEmitidos).Comando.Execute(null);
        Assert.IsType<ComprobantesViewModel>(vm.PestanaSeleccionada);

        // Otra aparte: la de la ventana ya está buscando sola, y acá no hay hilo de pantalla que ordene las dos búsquedas.
        var emitidos = new ComprobantesViewModel(api, false) { Texto = cliente.Codigo };
        emitidos.NotaCreditoPedida += _ => { };
        await emitidos.BuscarAsync();
        await emitidos.AbrirAsync();
        Assert.True(emitidos.PuedeNotaCredito);
        Assert.False(emitidos.PuedeAnular);

        var nota = new FacturacionViewModel(new ClienteApi(Admin), Sesion, ModoTrabajo.Blanco, TipoComprobante.NotaCredito);
        await nota.TraerOriginalAsync(emitidos.Detalle!);
        var fila = nota.Renglones[0];
        Assert.Equal((-3m, 2000m, 10m, -5400m), (fila.Cantidad, fila.PrecioUnitario, fila.Bonificacion, nota.Total));
        Assert.Contains(factura.NumeroCompleto, nota.TextoOriginal);
    }

    [Fact]
    public async Task La_nota_de_debito_cobra_un_concepto_sin_articulo()
    {
        var cliente = await ClienteAsync("Cliente moroso", "Monotributo", cuentaCorriente: true);
        var nota = new FacturacionViewModel(new ClienteApi(Admin), Sesion, ModoTrabajo.Blanco, TipoComprobante.NotaDebito) { CodigoCliente = cliente.Codigo };
        await nota.IniciarAsync();
        await nota.BuscarClientePorCodigoAsync();
        var fila = nota.Renglones[0];
        fila.Codigo = "Intereses por mora";
        await nota.BuscarArticuloAsync(fila);
        Assert.Equal((true, 1m, "", "Intereses por mora"), (fila.EsConcepto, fila.Cantidad, fila.Codigo, fila.Descripcion));
        fila.PrecioUnitario = 1210;
        Assert.Equal((1210m, 210m), (nota.Total, nota.Iva));

        var guardada = await ConfirmarAsync(new NuevoComprobanteDto("NotaDebito", cliente.Id,
            [new(null, 1, 1210, 0, "Intereses por mora")], [], CondicionVenta: "CuentaCorriente"));
        Assert.Equal((null, "Intereses por mora", 1210m), (guardada.Items[0].Codigo, guardada.Items[0].Descripcion, guardada.Total));
    }
}
