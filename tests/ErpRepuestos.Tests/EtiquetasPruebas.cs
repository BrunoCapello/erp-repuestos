using ErpRepuestos.Client.Impresion;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;
using ErpRepuestos.Contratos.Compras;
using ErpRepuestos.Contratos.Configuracion;

namespace ErpRepuestos.Tests;

/// <summary>Etiquetas de artículos en planchas A4.</summary>
public sealed class EtiquetasPruebas(BaseDeDatosDePrueba bd) : PruebasConApi(bd)
{
    [Fact]
    public void El_codigo_de_barras_sigue_la_norma()
    {
        // Ejemplo resuelto de la norma con dígitos: inicio C, 28, 32, control (105 + 28 + 64) % 103 = 94, fin.
        Assert.Equal("211232" + "322112" + "232121" + "131141" + "2331112", string.Concat(CodigoBarras.Codificar("2832")));

        // Con letras va de a un carácter: inicio, 5 letras, control y fin (13 módulos).
        Assert.Equal(11 * 7 + 13, CodigoBarras.Codificar("AB-12").Sum());

        // Impares: los dígitos de a dos, el cambio y el último suelto.
        Assert.Equal(11 * (1 + 6 + 1 + 1 + 1) + 13, CodigoBarras.Codificar("7791234567890").Sum());
        Assert.False(CodigoBarras.SePuede("ñandú"));
        Assert.False(CodigoBarras.SePuede(""));
    }

    [Fact]
    public void Las_etiquetas_se_reparten_en_hojas_desde_la_que_se_pide()
    {
        var datos = new DatosEtiquetasDto(new FormatoEtiquetasDto(), "Repuestos Demo", null);
        var etiquetas = Enumerable.Repeat(new Etiqueta("2832", "CAMARA DE PRUEBA CON UNA DESCRIPCION MUY LARGA QUE NO ENTRA EN DOS RENGLONES DE LA ETIQUETA", "2832", "$ 1.234,00"), 44).ToList();
        Assert.Equal(1, new PlanchaEtiquetas(datos, etiquetas).CantidadHojas);
        var corrida = new PlanchaEtiquetas(datos, etiquetas, 5);
        Assert.Equal((2, 2), (corrida.CantidadHojas, corrida.Imagenes(40).Count));
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(corrida.Pdf(), 0, 4));
        Assert.Null(new PlanchaEtiquetas(datos, []).Muestra(40));
    }

    [Fact]
    public async Task El_formato_se_valida_y_queda_guardado()
    {
        const string ruta = "/etiquetas/formato";
        await RechazaAsync(ruta, new FormatoEtiquetasDto(Columnas: 5), "ancho", put: true);
        await RechazaAsync(ruta, new FormatoEtiquetasDto(Filas: 12), "alto", put: true);
        await RechazaAsync(ruta, new FormatoEtiquetasDto(Ancho: 5), "20 x 10", put: true);
        await EnviarAsync<FormatoEtiquetasDto>(ruta, new FormatoEtiquetasDto(3, 7, 63.5m, 38.1m, 7.25m, 15.15m, 2.5m, 0, ConPrecio: true, ConBordes: false), put: true);

        var vm = new EtiquetasViewModel(new ClienteApi(Admin), new ClienteApi(Admin));
        await vm.IniciarAsync();
        Assert.Equal(("21 por hoja (63,5 x 38,1 mm)", true), (vm.Medida.Nombre, vm.ConPrecio));
        vm.Ancho = 60;
        Assert.Equal("Otra medida", vm.Medida.Nombre);
        vm.Ancho = 90;
        Assert.Null(vm.Muestra);
        Assert.Contains("no entra", vm.Resumen);
        vm.Medida = EtiquetasViewModel.Medidas[0];
        Assert.Equal((47, 11, true), (vm.Ancho, vm.FilasPlancha, vm.ConBordes));
        Assert.Equal("44 etiquetas por hoja.", vm.Resumen);
        vm.Medida = EtiquetasViewModel.Medidas[1]; // troquelada: sin borde
        Assert.Equal((70, false), (vm.Ancho, vm.ConBordes));
    }

    [Fact]
    public async Task El_codigo_sale_con_el_prefijo_pegado_y_las_barras_sin_el()
    {
        var articulo = await ArticuloAsync("Bujia con prefijo");
        await EnviarAsync<EmpresaDto>("/configuracion/empresa", (await LeerAsync<EmpresaDto>("/configuracion/empresa")) with { Nombre = "Repuestos Demo", PrefijoCodigo = "DEMO" }, put: true);
        var vm = new EtiquetasViewModel(new ClienteApi(Admin), new ClienteApi(Admin));
        await vm.IniciarAsync();
        vm.Buscador.Texto = articulo.Codigo;
        await vm.Buscador.BuscarAsync();
        IDocumentoImprimible? pedido = null;
        vm.DocumentoPedido += d => pedido = d;
        vm.Imprimir();
        var etiqueta = Assert.Single(Assert.IsType<PlanchaEtiquetas>(pedido).Etiquetas);
        Assert.Equal(("DEMO" + articulo.Codigo, articulo.Codigo), (etiqueta.Codigo, etiqueta.Barras));
    }

    [Fact]
    public async Task Se_arma_la_lista_por_codigo_por_descripcion_y_desde_una_compra()
    {
        var bujia = await ArticuloAsync("Bujia etiquetada corta");
        var otra = await ArticuloAsync("Bujia etiquetada larga");
        var vm = new EtiquetasViewModel(new ClienteApi(Admin), new ClienteApi(Admin));
        IDocumentoImprimible? pedido = null;
        vm.DocumentoPedido += d => pedido = d;
        await vm.IniciarAsync();
        vm.Imprimir();
        Assert.Contains("Agregá", vm.Error);

        vm.Buscador.Texto = bujia.Codigo;
        await vm.Buscador.BuscarAsync();
        vm.Filas[0].Cantidad = 20;
        vm.Buscador.Texto = "etiquetada larga";
        await vm.Buscador.BuscarAsync();
        Assert.Equal(otra.Id, vm.Filas[1].Articulo.Id); // coincide uno solo: se agrega sin preguntar
        vm.Buscador.Texto = bujia.Codigo;
        await vm.Buscador.BuscarAsync(); // repetido: suma en la misma fila
        Assert.Equal([21, 1], vm.Filas.Select(f => f.Cantidad));
        vm.Primera = 24;
        Assert.Equal("22 etiquetas en 2 hojas.", vm.Resumen);
        vm.Imprimir();
        Assert.Equal("Etiquetas (22)", pedido?.Nombre);

        vm.Vaciar();
        var proveedor = await EnviarAsync<ProveedorDto>("/proveedores", new GuardarProveedorDto(null, "Proveedor de etiquetas", null, null, "ConsumidorFinal"));
        var orden = await EnviarAsync<CompraDto>("/compras/comprobantes", new NuevaCompraDto("OrdenCompra", proveedor.Id,
            [new NuevoItemCompraDto(bujia.Id, null, 12, 1000), new NuevoItemCompraDto(null, "Flete", 1, 500)]));
        await vm.TraerAsync(orden);
        Assert.Equal((bujia.Codigo, 12), (Assert.Single(vm.Filas).Codigo, vm.Filas[0].Cantidad));
    }
}
