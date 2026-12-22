using System.IO.Compression;
using System.Text;
using ErpRepuestos.Client.Impresion;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;
using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Contratos.Clientes;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Domain.Ventas;

namespace ErpRepuestos.Tests;

/// <summary>Facturar notas de pedido desde la ventana "Pedidos pendientes". Cada artículo sale $ 2.420.</summary>
public sealed class PedidosPendientesPruebas(BaseDeDatosDePrueba bd) : PruebasConApi(bd)
{
    private static readonly Sesion Sesion = new("admin", "Administrador", false, [RolesPredefinidos.Administrador], Permisos.Todos);

    private ClienteApi Cliente => new(Admin);

    private async Task<FacturacionViewModel> FacturaAsync(string cliente)
    {
        var vm = new FacturacionViewModel(Cliente, Sesion, ModoTrabajo.Blanco, TipoComprobante.Factura);
        await vm.IniciarAsync();
        vm.CodigoCliente = cliente;
        await vm.BuscarClientePorCodigoAsync();
        return vm;
    }

    /// <summary>Una nota de pedido con todo preparado.</summary>
    private async Task<ComprobanteDto> PedidoAsync(ClienteDto cliente, decimal descuento, string? transporte, params (ArticuloDto Articulo, decimal Cantidad)[] items)
    {
        var np = await ConfirmarAsync(new NuevoComprobanteDto("NotaPedido", cliente.Id, items.Select(i => new NuevoItemDto(i.Articulo.Id, i.Cantidad)).ToList(), [],
            DescuentoPorcentaje: descuento, Transporte: transporte));
        return await EnviarAsync<ComprobanteDto>($"/comprobantes/{np.Id}/nota-pedido",
            new EditarNotaPedidoDto(np.Items.Select(i => new RenglonNotaPedidoDto(i.Id, i.ArticuloId, i.Cantidad, i.Cantidad)).ToList()), put: true);
    }

    [Fact]
    public async Task Se_elige_el_pedido_entero_o_articulos_sueltos_y_pasan_a_la_factura()
    {
        var cliente = await ClienteAsync("Taller pendientes", "Monotributo", cuentaCorriente: true);
        var (a, b, c) = (await ArticuloAsync("Casco pendiente"), await ArticuloAsync("Guante pendiente"), await ArticuloAsync("Traba pendiente"));
        await StockAsync(a.Id, 10);
        await StockAsync(b.Id, 1);
        await StockAsync(c.Id, 10);
        var primero = await PedidoAsync(cliente, 0, "Expreso de prueba", (a, 3), (b, 2));
        await PedidoAsync(cliente, 0, null, (c, 4));

        var vm = await FacturaAsync(cliente.Codigo);
        Assert.True(vm.EsCuentaCorriente); // tiene cuenta corriente: arranca ahí
        await vm.TraerPendientesAsync("NotaPedido");
        var p = vm.Pendientes;
        Assert.Equal([true, false, false, true, false], p.Lineas.Select(l => l.EsEncabezado));
        Assert.StartsWith($"Taller pendientes - Nota de pedido {primero.NumeroCompleto} - Fecha: ", p.Lineas[0].Texto);
        Assert.Equal([1, 2], p.Lineas.Skip(1).Take(2).Select(l => l.Item!.Linea));
        Assert.Equal([false, true, false], p.Lineas.Where(l => l.EsItem).Select(l => l.SinStock)); // hay 1 y pidió 2

        p.Aceptar();
        Assert.Contains("doble clic", p.Error);
        Assert.True(vm.MostrarPendientes);

        // Doble clic en la línea del pedido: todos sus artículos. Otra vez: ninguno.
        p.Alternar(p.Lineas[0]);
        Assert.Equal((2, 5m, 12_100m), (p.TotalLineas, p.TotalArticulos, p.TotalMonto));
        p.Alternar(p.Lineas[0]);
        Assert.Equal(0, p.TotalLineas);

        // Uno solo, y otro con menos de lo disponible (más no deja).
        p.Alternar(p.Lineas[1]);
        Assert.True(p.Lineas[1].Elegida);
        p.Lineas[4].AAgregar = 9;
        Assert.Equal(4m, p.Lineas[4].AAgregar);
        p.Lineas[4].AAgregar = 1;
        Assert.Equal((2, 4m, 9680m), (p.TotalLineas, p.TotalArticulos, p.TotalMonto));
        p.Confirmar(p.Lineas[1]); // Enter en una ya marcada acepta
        Assert.False(vm.MostrarPendientes);
        Assert.Equal([(a.Codigo, 3m), (c.Codigo, 1m)], vm.Renglones.Where(r => r.Cargado).Select(r => (r.Codigo, r.Cantidad!.Value)));
        Assert.Equal("Expreso de prueba", vm.TransporteElegido);

        // Al volver a abrir no se ofrece lo ya cargado.
        await vm.TraerPendientesAsync("NotaPedido");
        Assert.Equal(b.Codigo, Assert.Single(p.Lineas, l => l.EsItem).Item!.Articulo.Codigo);
        p.Cancelar();
        Assert.False(vm.MostrarPendientes);

        await vm.ConfirmarAsync();
        Assert.Null(vm.Error);
        Assert.Equal((9680m, "CuentaCorriente"), (vm.UltimoComprobante!.Total, vm.UltimoComprobante.CondicionVenta));
        var quedan = (await Cliente.PendientesAsync(cliente.Id)).Valor!;
        Assert.Equal([2m, 3m], quedan.SelectMany(q => q.Items).Select(i => i.Pendiente));
    }

    [Fact]
    public async Task Los_filtros_sacan_lo_que_no_se_ve_y_no_se_mezclan_descuentos()
    {
        var cliente = await ClienteAsync("Taller filtros", "Monotributo", cuentaCorriente: true);
        var (a, b) = (await ArticuloAsync("Casco filtro"), await ArticuloAsync("Guante filtro"));
        var primero = await PedidoAsync(cliente, 0, null, (a, 1), (b, 1));
        await PedidoAsync(cliente, 10, null, (a, 2));
        var vm = await FacturaAsync(cliente.Codigo);
        await vm.TraerPendientesAsync("NotaPedido");
        var p = vm.Pendientes;

        p.Alternar(p.Lineas[0]);
        p.CodigoArticulo = a.Codigo;
        Assert.Equal(4, p.Lineas.Count); // dos pedidos con un artículo cada uno
        Assert.Equal(1, p.TotalLineas);
        p.Agrupado = false;
        Assert.All(p.Lineas, l => Assert.True(l.EsItem));
        p.Agrupado = true;
        p.CodigoArticulo = "";
        p.Numero = primero.NumeroCompleto;
        Assert.Equal(3, p.Lineas.Count);
        p.Numero = "";
        p.Desde = DateTime.Today.AddDays(1);
        Assert.Empty(p.Lineas);
        p.Desde = null;

        p.Alternar(p.Lineas[0]);
        p.Alternar(p.Lineas[3]);
        p.Aceptar();
        Assert.Contains("distinto descuento", p.Error);
        p.Alternar(p.Lineas[0]);
        p.Aceptar();
        Assert.Equal((10m, 4356m), (vm.DescuentoPorcentaje, vm.Total));
    }

    [Fact]
    public void El_comprobante_se_guarda_en_excel_y_en_texto()
    {
        var tabla = new TablaExportable("Prueba", ["Código", "Descripción", "Total"], [["0012", "Cámara <17> & \"GBC\"", 1234.5m]]);
        using var zip = new ZipArchive(new MemoryStream(LibroExcel.Armar(tabla)));
        using var lector = new StreamReader(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open(), Encoding.UTF8);
        var hoja = lector.ReadToEnd();
        Assert.Contains("<v>1234.5</v>", hoja);
        Assert.Contains("<t>0012</t>", hoja); // el código sigue siendo texto: no pierde los ceros
        Assert.Contains("Cámara &lt;17&gt; &amp;", hoja);

        var texto = TextoImpreso.Armar(new Impreso(new("Repuestos Demo", null!, null!), "FACTURA", "0001-00000012", "A", null, [new("Vendedor", "Uno")], "CLIENTE",
            [new("R. social", "Taller")], [], [new("DETALLE", [new("Código", 1), new("Total", 1, true)], [["12", "$ 1.234,50"]])], [new("TOTAL", "$ 1.234,50", true)], []));
        Assert.Contains("Vendedor: Uno\r\n", texto);
        Assert.Contains("FACTURA A 0001-00000012\r\n", texto);
        Assert.Contains("Código       Total\r\n------------------\r\n12      $ 1.234,50\r\n", texto);
    }
}
