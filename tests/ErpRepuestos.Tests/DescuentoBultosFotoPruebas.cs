using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;
using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Domain.Ventas;
using SkiaSharp;

namespace ErpRepuestos.Tests;

/// <summary>Descuento general en pesos, bultos del remito y foto del artículo. Datos inventados.</summary>
public sealed class DescuentoBultosFotoPruebas(BaseDeDatosDePrueba bd) : PruebasConApi(bd)
{
    private static readonly Sesion Sesion = new("admin", "Administrador", false, [RolesPredefinidos.Administrador], Permisos.Todos);

    private ClienteApi Cliente => new(Admin);

    private async Task<FacturacionViewModel> PantallaAsync(TipoComprobante tipo, string cliente, string? articulo = null, decimal cantidad = 1)
    {
        var vm = new FacturacionViewModel(Cliente, Sesion, ModoTrabajo.Blanco, tipo);
        await vm.IniciarAsync();
        vm.CodigoCliente = cliente;
        await vm.BuscarClientePorCodigoAsync();
        if (articulo is not null)
        {
            vm.Renglones[0].Codigo = articulo;
            await vm.BuscarCodigoAsync(vm.Renglones[0]);
            vm.Renglones[0].Cantidad = cantidad;
        }

        return vm;
    }

    /// <summary>Una imagen lisa, con la mitad de arriba roja y la de abajo azul.</summary>
    private static byte[] Imagen(int ancho, int alto)
    {
        using var mapa = new SKBitmap(ancho, alto);
        using var lienzo = new SKCanvas(mapa);
        lienzo.Clear(SKColors.Blue);
        using var rojo = new SKPaint { Color = SKColors.Red };
        lienzo.DrawRect(0, 0, ancho, alto / 2f, rojo);
        using var datos = mapa.Encode(SKEncodedImageFormat.Png, 100);
        return datos.ToArray();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void El_descuento_en_pesos_da_justo_aunque_haya_varias_alicuotas(bool conIva)
    {
        RenglonACalcular[] renglones = [new(3, 33.33m, 0, AlicuotaIva.General), new(1, 33.34m, 0, AlicuotaIva.Reducida), new(1, 33.33m, 0, AlicuotaIva.Exento)];
        for (var importe = 0.01m; importe < 20; importe += 0.37m)
        {
            var t = CalculadoraComprobante.Calcular(conIva, renglones, 0, descuentoImporte: importe);
            Assert.Equal(importe, t.Descuento);

            // Como nota de crédito da lo mismo, en negativo.
            var nc = CalculadoraComprobante.Calcular(conIva, renglones.Select(r => r with { Cantidad = -r.Cantidad }).ToList(), 0, descuentoImporte: importe);
            Assert.Equal(-t.Total, nc.Total);
        }
    }

    [Fact]
    public async Task Descuento_en_pesos_en_factura_A_y_sus_controles()
    {
        var cliente = await ClienteAsync("Taller con descuento", "ResponsableInscripto");
        var a = await ArticuloAsync("Cubierta con descuento"); // $ 2.000 sin IVA
        await StockAsync(a.Id, 10);
        var pedido = new NuevoComprobanteDto("Factura", cliente.Id, [new(a.Id, 3)], [Efectivo(6050)], DescuentoImporte: 1000);
        var c = await ConfirmarAsync(pedido);
        Assert.Equal((6000m, 5000m, 1050m, 6050m, 1000m), (c.Subtotal, c.Neto, c.Iva21, c.Total, c.DescuentoImporte));
        Assert.Equal(16.66666667m, c.DescuentoPorcentaje);
        Assert.Equal(6050m, (await LeerAsync<ComprobanteDto>($"/comprobantes/{c.Id}")).Total);

        await RechazaAsync("/comprobantes", pedido with { DescuentoPorcentaje = 5 }, "no los dos");
        await RechazaAsync("/comprobantes", pedido with { DescuentoImporte = -1 }, "negativo");
        await RechazaAsync("/comprobantes", pedido with { DescuentoImporte = 6000.01m }, "no puede superar el subtotal");
    }

    [Fact]
    public async Task En_la_pantalla_se_usa_el_porcentaje_o_los_pesos_y_el_pedido_lo_lleva_a_la_factura()
    {
        var cliente = await ClienteAsync("Cliente descuento en pantalla", "Monotributo", cuentaCorriente: true);
        var a = await ArticuloAsync("Manija con descuento"); // $ 2.420 con IVA
        await StockAsync(a.Id, 10);
        var np = await PantallaAsync(TipoComprobante.NotaPedido, cliente.Codigo, a.Codigo, 2);
        np.DescuentoPorcentaje = 10;
        Assert.Equal(4356m, np.Total);
        np.DescuentoImporte = 340;
        Assert.Null(np.DescuentoPorcentaje);
        Assert.Equal((4500m, 340m, $"Descuento {7.02m:0.##} %"), (np.Total, np.ImporteDescuento, np.TextoDescuento));
        await np.ConfirmarAsync();
        Assert.Null(np.Error);
        Assert.Null(np.DescuentoImporte); // el siguiente arranca limpio
        var pedido = np.UltimoComprobante!;
        Assert.Equal(4500m, pedido.Total);

        await EnviarAsync<ComprobanteDto>($"/comprobantes/{pedido.Id}/nota-pedido",
            new EditarNotaPedidoDto([new(pedido.Items[0].Id, a.Id, 2, 2)]), put: true);
        var fa = await PantallaAsync(TipoComprobante.Factura, cliente.Codigo);
        await fa.TraerPendientesAsync("NotaPedido");
        fa.Pendientes.Alternar(fa.Pendientes.Lineas[0]);
        fa.Pendientes.Aceptar();
        Assert.Equal(4500m, fa.Total);

        fa.DescuentoImporte = 5000;
        await fa.ConfirmarAsync();
        Assert.Contains("no puede superar", fa.Error);
    }

    [Fact]
    public async Task El_remito_lleva_los_bultos_que_se_cargan_en_la_pantalla()
    {
        var cliente = await ClienteAsync("Cliente con bultos", "Monotributo", cuentaCorriente: true);
        var a = await ArticuloAsync("Caja con bultos");
        await StockAsync(a.Id, 10);
        var re = await PantallaAsync(TipoComprobante.Remito, cliente.Codigo, a.Codigo);
        Assert.True(re.LlevaBultos);
        Assert.False(re.PuedeGenerarRemito);
        re.Bultos = 4;
        await re.ConfirmarAsync();
        Assert.Null(re.Error);
        Assert.Equal(4, re.UltimoComprobante!.Bultos);

        var fa = await PantallaAsync(TipoComprobante.Factura, cliente.Codigo);
        Assert.False(fa.LlevaBultos);
        fa.GeneraRemito = true;
        Assert.True(fa.LlevaBultos);
    }

    [Fact]
    public async Task La_foto_es_opcional_se_achica_y_se_ve_al_vender()
    {
        var a = await ArticuloAsync("Optica con foto");
        var otro = await ArticuloAsync("Optica sin foto");
        var vm = new ArticulosViewModel(Cliente, puedeEditar: true);
        await vm.IniciarAsync();
        vm.FiltroDescripcion.Texto = "optica con foto";
        await vm.BuscarCommand.ExecuteAsync(null);
        await Esperar(() => vm.Ficha?.Id == a.Id);
        Assert.False(vm.TieneFoto);
        vm.EditarCommand.Execute(null);
        vm.PonerFoto([1, 2, 3]);
        Assert.Contains("no es una imagen", vm.Error);
        vm.PonerFoto(Imagen(3000, 1500));
        await vm.GuardarCommand.ExecuteAsync(null);
        Assert.Null(vm.Error);
        Assert.True(vm.Ficha!.TieneFoto);

        var guardada = (await Cliente.FotoArticuloAsync(a.Id)).Valor!.Datos!;
        using (var mapa = SKBitmap.Decode(guardada))
        {
            Assert.Equal((1200, 600), (mapa.Width, mapa.Height));
            Assert.True(mapa.GetPixel(600, 100).Red > 200 && mapa.GetPixel(600, 500).Blue > 200);
        }

        var cliente = await ClienteAsync("Cliente mira la foto");
        var fa = await PantallaAsync(TipoComprobante.Factura, cliente.Codigo, a.Codigo);
        fa.RenglonActual = fa.Renglones[0];
        await Esperar(() => fa.FotoArticulo is not null);
        fa.Renglones[1].Codigo = otro.Codigo;
        await fa.BuscarCodigoAsync(fa.Renglones[1]);
        fa.RenglonActual = fa.Renglones[1];
        Assert.Null(fa.FotoArticulo);

        vm.EditarCommand.Execute(null);
        vm.QuitarFotoCommand.Execute(null);
        vm.CancelarCommand.Execute(null);
        await Esperar(() => vm.TieneFoto); // se arrepintió: vuelve la que estaba
        vm.EditarCommand.Execute(null);
        vm.QuitarFotoCommand.Execute(null);
        await vm.GuardarCommand.ExecuteAsync(null);
        Assert.False(vm.Ficha!.TieneFoto);
        Assert.False((await Cliente.FotoArticuloAsync(a.Id)).Correcto);
        await RechazaAsync($"/articulos/{a.Id}/foto", new FotoArticuloDto([1, 2, 3]), "PNG o JPG", put: true);
    }

    private static async Task Esperar(Func<bool> listo)
    {
        for (var n = 0; n < 100 && !listo(); n++)
        {
            await Task.Delay(50, Ct);
        }

        Assert.True(listo());
    }
}
