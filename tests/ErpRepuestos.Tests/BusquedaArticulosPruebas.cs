using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;
using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Contratos.Compras;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Contratos.Inventario;
using ErpRepuestos.Domain.Compras;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Ventas;

namespace ErpRepuestos.Tests;

/// <summary>Una sola barra en todas las pantallas: código propio, código de origen o descripción.</summary>
public sealed class BusquedaArticulosPruebas(BaseDeDatosDePrueba bd) : PruebasConApi(bd)
{
    private static readonly Sesion Sesion = new("admin", "Administrador", false, [RolesPredefinidos.Administrador], Permisos.Todos);

    [Fact]
    public async Task Primero_el_codigo_propio_despues_el_de_origen_y_al_final_la_descripcion()
    {
        var (uno, dos) = (await ProveedorAsync("Barra Uno"), await ProveedorAsync("Barra Dos"));
        var propio = await ArticuloAsync("Barra zapata", null, (uno.Id, "BZ-10"));
        // El código de origen de este es el número con el que nosotros llamamos al otro.
        var cruzado = await ArticuloAsync("Barra amortiguador", null, (uno.Id, "OTRO-1"), (dos.Id, propio.Codigo));
        var gemelo = await ArticuloAsync("Barra retén", null, (dos.Id, "bz-10"));
        var conNumero = await ArticuloAsync($"Barra kit {propio.Codigo} dientes", null);

        // El mismo número es código de uno y de origen de otro: los dos, primero el propio. El de la descripción no molesta.
        var r = await ElegirAsync(propio.Codigo);
        Assert.True(r.PorCodigo);
        Assert.Equal([propio.Id, cruzado.Id], r.Articulos.Select(a => a.Id));
        Assert.Equal(("Barra Dos", propio.Codigo), (r.Articulos[1].Proveedor, r.Articulos[1].CodigoProveedor)); // el proveedor de ese código

        // Dos proveedores con el mismo código de origen, sin importar mayúsculas.
        r = await ElegirAsync(" bz-10 ");
        Assert.True(r.PorCodigo);
        Assert.Equal([gemelo.Id, propio.Id], r.Articulos.Select(a => a.Id));

        // Palabras sueltas en cualquier orden; y si nada coincide, una parte del código de origen.
        r = await ElegirAsync("amortig barra");
        Assert.False(r.PorCodigo);
        Assert.Equal(cruzado.Id, Assert.Single(r.Articulos).Id);
        r = await ElegirAsync("tro-1");
        Assert.Equal((false, cruzado.Id), (r.PorCodigo, Assert.Single(r.Articulos).Id));
        Assert.Empty((await ElegirAsync("barra inexistente")).Articulos);
        Assert.Empty((await ElegirAsync("  ")).Articulos);

        // Los listados juntan todo, con el código adelante.
        var pagina = await LeerAsync<PaginaDto<ArticuloResumenDto>>($"/articulos?texto={propio.Codigo}");
        Assert.Equal([propio.Id, cruzado.Id, conNumero.Id], pagina.Items.Select(a => a.Id));
        Assert.Equal([cruzado.Id], (await LeerAsync<PaginaDto<ArticuloResumenDto>>($"/articulos?texto={propio.Codigo}&proveedor={dos.Id}")).Items.Select(a => a.Id));
        var stock = await LeerAsync<ConsultaStockDto>("/stock?texto=bz-10");
        Assert.Equal([propio.Id, gemelo.Id], stock.Items.Select(i => i.ArticuloId)); // el inventario va por código

        // En una compra valen los códigos de origen de ese proveedor, no los de otros.
        Assert.Equal([propio.Id], (await LeerAsync<BusquedaArticulosDto<ArticuloCompraDto>>($"/compras/articulos?texto=BZ-10&proveedorId={uno.Id}")).Articulos.Select(a => a.Id));
        Assert.Equal([gemelo.Id], (await LeerAsync<BusquedaArticulosDto<ArticuloCompraDto>>($"/compras/articulos?texto=BZ-10&proveedorId={dos.Id}")).Articulos.Select(a => a.Id));
    }

    [Fact]
    public async Task Un_dado_de_baja_no_se_ofrece_para_cargar()
    {
        var p = await ProveedorAsync("Barra Bajas");
        var a = await ArticuloAsync("Barra dada de baja", null, (p.Id, "BAJA-1"));
        await EnviarAsync<ArticuloDto>($"/articulos/{a.Id}/baja", new { });
        foreach (var texto in new[] { a.Codigo, "BAJA-1", "dada baja barra" })
        {
            Assert.DoesNotContain((await ElegirAsync(texto)).Articulos, x => x.Id == a.Id);
        }
    }

    [Fact]
    public async Task En_la_factura_uno_se_carga_solo_y_varios_se_eligen()
    {
        var p = await ProveedorAsync("Barra Factura");
        var a = await ArticuloAsync("Barrita cadena corta", null, (p.Id, "CAD-1"));
        var b = await ArticuloAsync("Barrita cadena larga", null, (p.Id, "CAD-2"));
        var vm = await FacturaAsync();

        await Buscar("cad-2");
        Assert.False(vm.MostrarSeleccion);
        Assert.Equal((b.Codigo, "Barrita cadena larga", 1m, 1), (vm.Renglones[0].Codigo, vm.Renglones[0].Descripcion, vm.Renglones[0].Cantidad, vm.Renglones[0].AnchoBusqueda));

        await Buscar("cadena barrita");
        Assert.True(vm.MostrarSeleccion);
        Assert.False(vm.Renglones[1].Cargado); // no se carga solo
        Assert.Equal([("CAD-1", "Barra Factura"), ("CAD-2", "Barra Factura")], vm.ResultadosArticulos.Select(x => (x.CodigoProveedor!, x.Proveedor!)));
        vm.CancelarSeleccion();
        Assert.Equal("cadena barrita", vm.Renglones[1].Codigo); // para corregir lo escrito
        await vm.BuscarArticuloAsync(vm.Renglones[1]);
        vm.ElegirArticulo(null);
        Assert.Equal(a.Codigo, vm.Renglones[1].Codigo);

        // En un renglón cargado la misma celda cambia el artículo; sin el Enter no deja seguir y con Esc vuelve.
        var fila = vm.Renglones[1];
        fila.Codigo = "cadena barrita";
        vm.ConfirmarFila(fila);
        Assert.Contains("falta el Enter", vm.Error);
        await vm.BuscarArticuloAsync(fila);
        vm.CancelarSeleccion();
        Assert.Equal((a.Codigo, a.Id), (fila.Codigo, fila.Articulo!.Id));
        fila.Codigo = "CAD-2";
        await vm.BuscarArticuloAsync(fila);
        Assert.Equal(b.Id, fila.Articulo!.Id);

        await Buscar("nada de nada");
        Assert.Contains("nada de nada", vm.Error);

        Task Buscar(string texto)
        {
            vm.Renglones[^1].Codigo = texto;
            return vm.BuscarArticuloAsync(vm.Renglones[^1]);
        }
    }

    [Fact]
    public async Task En_la_nota_de_debito_un_codigo_trae_el_articulo_y_lo_demas_es_un_concepto()
    {
        var a = await ArticuloAsync("Barra de gastos", null);
        var vm = await FacturaAsync(TipoComprobante.NotaDebito);
        var fila = vm.Renglones[0];
        fila.Codigo = "gastos";
        await vm.BuscarArticuloAsync(fila);
        Assert.Equal((true, "gastos"), (fila.EsConcepto, fila.Descripcion)); // aunque haya un artículo que se llame parecido
        fila.PrecioUnitario = 500;
        fila.Codigo = a.Codigo;
        await vm.BuscarArticuloAsync(fila);
        Assert.Equal((false, a.Id, 2), (fila.EsConcepto, fila.Articulo!.Id, vm.Renglones.Count));
        fila.Codigo = "Intereses";
        await vm.BuscarArticuloAsync(fila);
        Assert.Equal((true, null, null), (fila.EsConcepto, fila.Articulo, fila.PrecioUnitario)); // el precio era del artículo
    }

    [Fact]
    public async Task En_la_planilla_de_pedidos_se_agrega_y_se_cambia_un_articulo()
    {
        var p = await ProveedorAsync("Barra Planilla");
        var a = await ArticuloAsync("Barral espejo izquierdo", null, (p.Id, "ESP-I"));
        var b = await ArticuloAsync("Barral espejo derecho", null, (p.Id, "ESP-D"));
        var cliente = await ClienteAsync("Taller barra planilla", "Monotributo", cuentaCorriente: true);
        await ConfirmarAsync(new NuevoComprobanteDto("NotaPedido", cliente.Id, [new NuevoItemDto(a.Id, 2, 100)], []));
        var vm = new PlanillaPedidosViewModel(new ClienteApi(Admin)) { Texto = "Taller barra planilla" };
        await vm.IniciarAsync();
        await vm.AbrirAsync();

        vm.Renglones[1].Codigo = "barral espejo";
        await vm.BuscarArticuloAsync(vm.Renglones[1]);
        Assert.True(vm.MostrarSeleccion);
        vm.Resultado = vm.Resultados.Single(x => x.Id == b.Id);
        vm.ElegirArticulo();
        Assert.Equal((b.Codigo, 1m, 3), (vm.Renglones[1].Codigo, vm.Renglones[1].Cantidad, vm.Renglones.Count));

        vm.Renglones[0].PrecioUnitario = 77;
        await vm.BuscarArticuloAsync(vm.Renglones[0]); // Enter sin cambiar nada: no toca el precio
        Assert.Equal(77, vm.Renglones[0].PrecioUnitario);
        vm.Renglones[0].Codigo = "barral";
        await vm.BuscarArticuloAsync(vm.Renglones[0]);
        vm.CancelarSeleccion();
        Assert.Equal((a.Codigo, a.Id), (vm.Renglones[0].Codigo, vm.Renglones[0].ArticuloId));
        await vm.GuardarAsync();
        Assert.Null(vm.Error);
    }

    [Fact]
    public async Task En_la_compra_se_distingue_un_articulo_un_gasto_y_un_codigo_que_falta()
    {
        var p = await ProveedorAsync("Barra Compra");
        var a = await ArticuloAsync("Barreta de flete", null);
        var vm = new CompraViewModel(new ClienteApi(Admin), TipoCompra.Factura, ModoTrabajo.Blanco, "x");
        await vm.IniciarAsync();
        await vm.Buscador.ElegirAsync(new CuentaElegida(p.Id, p.Codigo, p.RazonSocial, null));
        var fila = vm.Filas[0];

        // Se parece a un artículo pero puede ser un gasto: se pregunta aunque haya uno solo.
        fila.Codigo = "barreta flete";
        await vm.BuscarArticuloAsync(fila);
        Assert.True(vm is { MostrarSeleccion: true, PuedeSerGasto: true });
        vm.CargarComoConcepto();
        Assert.Equal((true, "barreta flete", ""), (fila.EsConcepto, fila.Descripcion, fila.Codigo));

        // Solo números: puede ser un código nuestro mal tipeado, no se guarda ni pasa a gasto.
        fila = vm.Filas[1];
        fila.Codigo = "987654321";
        await vm.BuscarArticuloAsync(fila);
        Assert.Contains("987654321", vm.Error);
        Assert.Equal((false, null), (fila.Cargado, fila.OrigenSinArticulo));

        // Letras y números: es un código de origen nuevo, para el artículo que se cargue ahí.
        fila.Codigo = "BRT-55";
        await vm.BuscarArticuloAsync(fila);
        Assert.Contains("queda guardado", vm.Error);
        fila.Codigo = a.Codigo;
        await vm.BuscarArticuloAsync(fila);
        Assert.Equal((a.Codigo, "BRT-55", "BRT-55"), (fila.Codigo, fila.CodigoOrigen, fila.OrigenNuevo));
        vm.UsarConcepto(vm.Filas[2], "Repuesto F100");
        Assert.True(vm.Filas[2].EsConcepto);
    }

    [Fact]
    public async Task El_ajuste_de_stock_no_graba_si_se_escribio_otra_cosa()
    {
        var a = await ArticuloAsync("Barra ajuste uno", null);
        await ArticuloAsync("Barra ajuste dos", null);
        var vm = new AjusteStockViewModel(new ClienteApi(Admin), new ClienteApi(Admin));
        await vm.IniciarAsync();
        vm.Buscador.Texto = "ajuste barra";
        await vm.Buscador.BuscarAsync();
        Assert.True(vm.Buscador.MostrarCoincidencias);
        Assert.Null(vm.Articulo);
        vm.Buscador.Coincidencia = vm.Buscador.Coincidencias.Single(x => x.Id == a.Id);
        await vm.Buscador.ElegirAsync();
        Assert.Equal(a.Id, vm.Articulo?.Id);
        vm.CantidadIngreso = 5;
        vm.Buscador.Texto = "otra";
        await vm.GrabarCommand.ExecuteAsync(null);
        Assert.Contains(a.Codigo, vm.Error);
        Assert.Equal(0, vm.StockDeposito);
        vm.Buscador.Mostrar(a.Codigo, a.Descripcion);
        await vm.GrabarCommand.ExecuteAsync(null);
        Assert.Equal(5, vm.StockDeposito);
    }

    private async Task<FacturacionViewModel> FacturaAsync(TipoComprobante tipo = TipoComprobante.Factura)
    {
        var cliente = await ClienteAsync($"Cliente barra {Guid.NewGuid():N}", "Monotributo", cuentaCorriente: true);
        var vm = new FacturacionViewModel(new ClienteApi(Admin), Sesion, ModoTrabajo.Blanco, tipo) { Buscador = { Texto = cliente.Codigo } };
        await vm.IniciarAsync();
        await vm.Buscador.BuscarAsync();
        return vm;
    }

    private Task<BusquedaArticulosDto<ArticuloResumenDto>> ElegirAsync(string texto) =>
        LeerAsync<BusquedaArticulosDto<ArticuloResumenDto>>($"/articulos/elegir?texto={Uri.EscapeDataString(texto)}");

    private Task<ProveedorDto> ProveedorAsync(string razonSocial) =>
        EnviarAsync<ProveedorDto>("/proveedores", new GuardarProveedorDto(null, razonSocial, null, null, "ConsumidorFinal"));

    private Task<ArticuloDto> ArticuloAsync(string descripcion, string? codigo, params (Guid Proveedor, string Codigo)[] proveedores) =>
        EnviarAsync<ArticuloDto>("/articulos", new GuardarArticuloDto(codigo, descripcion, null, null, null, "Pesos", 1000, 50, null, "General", null, null, null, 0, null,
            Proveedores: proveedores.Select(p => new GuardarArticuloProveedorDto(p.Proveedor, p.Codigo)).ToList()));
}
