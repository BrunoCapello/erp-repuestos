using ErpRepuestos.Client.Impresion;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;
using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Contratos.Compras;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Contratos.Inventario;
using ErpRepuestos.Contratos.Ventas;

namespace ErpRepuestos.Tests;

/// <summary>Lista de precios impresa, stock bajo mínimo, costos por proveedor y compras por provincia. Datos inventados.</summary>
public sealed class ListadosPruebas(BaseDeDatosDePrueba bd) : PruebasConApi(bd)
{
    private static readonly EmpresaDto Demo = new("Empresa Demo SA");

    private Task<ProveedorDto> ProveedorAsync(string razon, string? provincia = null) =>
        EnviarAsync<ProveedorDto>("/proveedores", new GuardarProveedorDto(null, razon, null, null, "ConsumidorFinal", Provincia: provincia));

    private async Task<ArticuloDto> ArticuloDeAsync(string descripcion, decimal costo, Guid? marca = null, decimal minimo = 0, params ProveedorDto[] proveedores) =>
        await EnviarAsync<ArticuloDto>("/articulos", new GuardarArticuloDto(null, descripcion, null, null, marca, "Pesos", costo, 100, 50, "General", null, null, null,
            minimo, null, MargenMecanicos: 80, Proveedores: proveedores.Select((p, i) => new GuardarArticuloProveedorDto(p.Id, $"ORI-{i}")).ToList()));

    [Fact]
    public async Task La_lista_de_precios_se_filtra_y_se_imprime_sin_costo_ni_proveedor()
    {
        var marca = await EnviarAsync<ClasificacionDto>("/marcas", new GuardarClasificacionDto("Marca de la lista"));
        var proveedor = await ProveedorAsync("Proveedor reservado");
        var con = await ArticuloDeAsync("Cadena de la lista", 1000, marca.Id, 0, proveedor);
        await ArticuloDeAsync("Cadena sin precio", 0, marca.Id, 0, proveedor);
        await ArticuloDeAsync("Cadena de otra marca", 1000);

        var vm = new ListasPreciosViewModel(new ClienteApi(Admin), puedeEditar: true, veCostos: true);
        await vm.IniciarAsync();
        ListaParaImprimir? pedida = null;
        vm.ListadoPedido += l => pedida = l;

        // Una marca que no existe no se toma como "todas".
        vm.FiltroMarca.Texto = "marca que no existe";
        await vm.ImprimirCommand.ExecuteAsync(null);
        Assert.Contains("No existe", vm.Error);
        Assert.Null(pedida);

        vm.FiltroMarca.Texto = "marca de la lista";
        vm.FiltroProveedor.Texto = proveedor.Codigo;
        await vm.BuscarCommand.ExecuteAsync(null);
        Assert.Equal(2, vm.Total);
        await vm.ImprimirCommand.ExecuteAsync(null);
        Assert.Null(vm.Error);
        Assert.Equal(con.Id, Assert.Single(pedida!.Articulos).Id);

        var publico = ArmadorImpresos.ListaPrecios(Demo, pedida);
        Assert.Equal("Lista de precios público", publico.Titulo);
        Assert.Equal([con.Codigo, "Cadena de la lista", "Marca de la lista", "2.420,00"], publico.Tablas[0].Filas[0]);
        var texto = TextoImpreso.Armar(publico);
        Assert.DoesNotContain("reservado", texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("1.000,00", texto);

        // Las otras dos arrancan sin IVA, como en la grilla.
        vm.ListaImpresa = ListasPreciosViewModel.Listas.Single(l => l.Valor == "Mayorista");
        Assert.False(vm.ConIva);
        await vm.ImprimirCommand.ExecuteAsync(null);
        Assert.Equal("1.500,00", ArmadorImpresos.ListaPrecios(Demo, pedida).Tablas[0].Filas[0][^1]);

        vm.ListaImpresa = ListasPreciosViewModel.Listas.Single(l => l.Valor == "Todas");
        await vm.ImprimirCommand.ExecuteAsync(null);
        var tres = ArmadorImpresos.ListaPrecios(Demo, pedida);
        Assert.Equal(["2.000,00", "1.800,00", "1.500,00"], tres.Tablas[0].Filas[0][3..]);

        await vm.LimpiarFiltrosCommand.ExecuteAsync(null);
        Assert.True(vm.Total >= 3);
    }

    [Fact]
    public async Task La_vista_preliminar_de_un_listado_largo_se_corta_pero_el_documento_sale_entero()
    {
        var articulos = Enumerable.Range(1, 2000).Select(i => new ArticuloResumenDto(Guid.NewGuid(), $"{i:0000}", "Artículo inventado", null, null, "Pesos", null,
            new PreciosDto(null, 100, 121, null, 80, 96.8m), true)).ToList();
        var lista = ArmadorImpresos.ListaPrecios(Demo, new ListaParaImprimir(articulos, "Publico", true, ""));
        Assert.True(lista.CantidadHojas > ImpresionViewModel.MaximoVistaPrevia);

        var vm = new ImpresionViewModel(new ClienteApi(Admin), new SinImpresora(), lista);
        await vm.IniciarAsync();
        Assert.Equal(ImpresionViewModel.MaximoVistaPrevia, vm.Hojas.Count);
        Assert.Contains($"de {lista.CantidadHojas} hojas", vm.Aviso);
        Assert.NotNull(vm.Excel());
    }

    private sealed class SinImpresora : IImpresora
    {
        public Task<IReadOnlyList<string>> ListarAsync() => Task.FromResult<IReadOnlyList<string>>([]);

        public Task ImprimirAsync(IDocumentoImprimible impreso, string impresora, int copias) => Task.CompletedTask;

        public void Abrir(string archivo) { }
    }

    [Fact]
    public async Task Los_costos_se_actualizan_por_proveedor()
    {
        var aumenta = await ProveedorAsync("Proveedor que aumenta");
        var otro = await ProveedorAsync("Proveedor que no aumenta");
        var suyo = await ArticuloDeAsync("Bujía del que aumenta", 1000, null, 0, aumenta);
        var compartido = await ArticuloDeAsync("Bujía de los dos", 2000, null, 0, otro, aumenta);
        var ajeno = await ArticuloDeAsync("Bujía del otro", 3000, null, 0, otro);

        var vm = new ActualizacionCostosViewModel(new ClienteApi(Admin)) { Porcentaje = 10 };
        await vm.IniciarAsync();
        vm.Proveedor.Texto = "Proveedor que"; // hay dos: no se puede adivinar
        await vm.VistaPreviaCommand.ExecuteAsync(null);
        Assert.Contains("Elegí el proveedor", vm.Error);
        Assert.False(vm.AplicarCommand.CanExecute(null));

        vm.Proveedor.Texto = aumenta.Codigo;
        await vm.VistaPreviaCommand.ExecuteAsync(null);
        Assert.Null(vm.Error);
        Assert.Equal(2, vm.Cantidad);

        // Cambiar el proveedor descarta la vista previa.
        vm.Proveedor.Texto = otro.Codigo;
        Assert.False(vm.HayVistaPrevia);
        vm.Proveedor.Texto = aumenta.Codigo;
        await vm.VistaPreviaCommand.ExecuteAsync(null);
        vm.AplicarCommand.Execute(null);
        await vm.ConfirmarCommand.ExecuteAsync(null);

        async Task<decimal?> Costo(ArticuloDto a) => (await LeerAsync<ArticuloDto>($"/articulos/{a.Id}")).Costo;
        Assert.Equal((1100m, 2200m, 3000m), (await Costo(suyo), await Costo(compartido), await Costo(ajeno)));
    }

    [Fact]
    public async Task El_stock_bajo_minimo_muestra_lo_que_falta_aunque_este_en_cero()
    {
        var marca = await EnviarAsync<ClasificacionDto>("/marcas", new GuardarClasificacionDto("Marca con mínimos"));
        var enCero = await ArticuloDeAsync("Filtro en cero", 100, marca.Id, 5);
        var pocos = await ArticuloDeAsync("Filtro con pocos", 100, marca.Id, 5);
        var justo = await ArticuloDeAsync("Filtro justo", 100, marca.Id, 5);
        await ArticuloDeAsync("Filtro sin mínimo", 100, marca.Id);
        await StockAsync(pocos.Id, 2);
        await StockAsync(justo.Id, 5);

        var api = new ClienteApi(Admin);
        var vm = new ConsultaStockViewModel(api, api, veCostos: true);
        await vm.IniciarAsync();
        (IReadOnlyList<StockArticuloDto> Filas, bool BajoMinimo, string Filtro) pedido = default;
        vm.ListadoPedido += (filas, bajo, filtro) => pedido = (filas, bajo, filtro);
        vm.FiltroMarca.Texto = "Marca con mínimos";
        vm.BajoMinimo = true;
        await vm.ActualizarCommand.ExecuteAsync(null);
        Assert.True(vm.ConMinimo);
        Assert.Equal([(enCero.Id, 5m), (pocos.Id, 3m)], vm.Filas.Select(f => (f.Dato.ArticuloId, f.Dato.Faltan)).OrderByDescending(f => f.Item2));

        vm.ImprimirCommand.Execute(null);
        Assert.Contains("marca Marca con mínimos", pedido.Filtro);
        var impreso = ArmadorImpresos.ListadoStock(Demo, pedido.Filas!, pedido.BajoMinimo, pedido.Filtro!);
        Assert.All(impreso.Tablas[0].Filas, f => Assert.Equal(impreso.Tablas[0].Columnas.Count, f.Length));
        Assert.Contains("Faltan", impreso.Tablas[0].Columnas.Select(c => c.Titulo));
        var tabla = ((IExportable)vm).Exportar()!;
        Assert.All(tabla.Filas, f => Assert.Equal(tabla.Titulos.Count, f.Length));

        // Sin la tilde vuelve a mandar "Con stock".
        vm.BajoMinimo = false;
        await vm.ActualizarCommand.ExecuteAsync(null);
        Assert.False(vm.ConMinimo);
        Assert.Equal(2, vm.Filas.Count);
    }

    [Fact]
    public async Task Las_compras_se_suman_por_provincia_y_los_gastos_van_aparte()
    {
        var a = await ArticuloDeAsync("Repuesto por provincia", 100);
        var uno = await ProveedorAsync("Provincia Uno", "Córdoba");
        var dos = await ProveedorAsync("Provincia Dos", "CORDOBA ");
        var sin = await ProveedorAsync("Provincia Tres");
        var numero = 9000;
        Task Grabar(ProveedorDto p, string tipo, params NuevoItemCompraDto[] items) => EnviarAsync<CompraDto>("/compras/comprobantes",
            new NuevaCompraDto(tipo, p.Id, items, "A", 9, ++numero) with { CuentaContable = "Fletes", PercepcionIibb = tipo == "Factura" ? 10 : 0 });
        await Grabar(uno, "Factura", new(a.Id, null, 10, 100), new(null, "Flete de la compra", 1, 200));
        await Grabar(dos, "Factura", new NuevoItemCompraDto(null, "Luz del depósito", 1, 300, PorcentajeIva: 27));
        await Grabar(sin, "Factura", new NuevoItemCompraDto(a.Id, null, 1, 50));

        var libro = await LeerAsync<LibroIvaDto>("/compras/libro-iva?texto=Provincia");
        Assert.Equal(2, libro.PorProvincia.Count);
        var cordoba = libro.PorProvincia.Single(p => p.Provincia.Contains("rdoba", StringComparison.OrdinalIgnoreCase));
        Assert.Equal((2, 1000m, 500m, 1500m, 20m), (cordoba.Cantidad, cordoba.Mercaderia, cordoba.Gastos, cordoba.Neto, cordoba.PercepcionIibb));
        Assert.Equal(50m, libro.PorProvincia.Single(p => p.Provincia == "Sin provincia").Mercaderia);
        Assert.Equal(libro.Totales.Total, libro.PorProvincia.Sum(p => p.Total));
        Assert.Equal(["Flete de la compra", "Luz del depósito"], libro.Gastos.Select(g => g.Detalle).Order());
        Assert.All(libro.Gastos, g => Assert.Equal("Fletes", g.Cuenta));

        var vm = new LibroIvaViewModel(new ClienteApi(Admin)) { Titular = "Provincia" };
        await vm.IniciarAsync();
        foreach (var solapa in (int[])[2, 3])
        {
            vm.Solapa = solapa;
            var tabla = vm.Exportar()!;
            Assert.Equal(3, tabla.Filas.Count);
            Assert.All(tabla.Filas, f => Assert.Equal(tabla.Titulos.Count, f.Length));
        }

        Assert.Equal(500m, vm.Exportar()!.Filas[^1][^1]);

        // En ventas no hay mercadería ni gastos por separado.
        var api = new ClienteApi(Admin);
        var ventas = new LibroIvaViewModel(api, api, api) { Solapa = 2 };
        await ventas.IniciarAsync();
        var deVentas = ventas.Exportar()!;
        Assert.DoesNotContain("Gastos", deVentas.Titulos);
        Assert.All(deVentas.Filas, f => Assert.Equal(deVentas.Titulos.Count, f.Length));
    }
}
