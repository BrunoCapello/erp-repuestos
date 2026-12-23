using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Tests;

/// <summary>Las pantallas de artículos, clasificaciones y cotización contra la API real (base de prueba).</summary>
public sealed class PantallaArticulosPruebas(BaseDeDatosDePrueba bd) : IClassFixture<BaseDeDatosDePrueba>, IAsyncLifetime
{
    private ApiDePrueba api = null!;
    private ClienteApi cliente = null!;

    public async ValueTask InitializeAsync()
    {
        api = new ApiDePrueba(bd.CadenaConexion);
        cliente = new ClienteApi(await api.ComoAdminAsync());
    }

    public async ValueTask DisposeAsync() => await api.DisposeAsync();

    [Fact]
    public async Task Flujo_completo_marca_cotizacion_alta_busqueda_y_edicion()
    {
        var clasificaciones = new ClasificacionesViewModel(cliente);
        await clasificaciones.IniciarAsync();
        var marcas = clasificaciones.Listas.Single(l => l.Titulo == "Marcas");
        marcas.NuevoCommand.Execute(null);
        marcas.Nombre = "Vini";
        await marcas.GuardarCommand.ExecuteAsync(null);
        Assert.Null(marcas.Error);

        var cotizacion = new CotizacionViewModel(cliente);
        await cotizacion.IniciarAsync();
        cotizacion.NuevoValor = 1000;
        await cotizacion.GuardarCommand.ExecuteAsync(null);
        Assert.Equal(1000m, cotizacion.Vigente?.Valor);

        var vm = new ArticulosViewModel(cliente, puedeDatos: true, puedeUbicacion: true, puedePrecios: true, veCostos: true);
        await vm.IniciarAsync();
        vm.NuevoCommand.Execute(null);
        vm.Descripcion = "Cubierta trasera 90/90-18";
        vm.Marca = vm.Marcas.Single(m => m.Nombre == "Vini");
        vm.MonedaCosto = ArticulosViewModel.Monedas.Single(m => m.Valor == "Dolares");
        vm.Costo = 20;
        vm.MargenPublico = 50;
        vm.Aplicaciones = "Honda CG Titan, Wave";
        vm.CodigosAlternativos = "VN-9018, 909018";

        // La vista previa usa la misma cuenta que el servidor: 20 USD + 50 % × 1000 = 30.000 + 21 % IVA.
        Assert.Equal(30_000m, vm.PublicoNeto);
        Assert.Equal(36_300m, vm.PublicoFinal);
        Assert.Equal("propio", vm.TextoMargenPublico);

        await vm.GuardarCommand.ExecuteAsync(null);
        Assert.Null(vm.Error);
        Assert.False(vm.Editando);
        Assert.Equal(36_300m, vm.Ficha?.Precios.PublicoFinal);
        Assert.Equal(["VN-9018", "909018"], vm.Ficha?.CodigosAlternativos);

        vm.FiltroTexto.Texto = "trasera cubierta";
        await vm.ActualizarCommand.ExecuteAsync(null);
        var encontrado = Assert.Single(vm.Articulos);
        Assert.Equal("Vini", encontrado.Marca);

        vm.MargenPublico = 60;
        await vm.GuardarCommand.ExecuteAsync(null);
        Assert.Equal(32_000m, vm.Ficha?.Precios.PublicoNeto);
    }

    [Fact]
    public async Task Un_codigo_no_numerico_se_avisa_sin_llamar_al_servidor()
    {
        var vm = new ArticulosViewModel(cliente, puedeDatos: true, puedeUbicacion: true, puedePrecios: true, veCostos: true);
        await vm.IniciarAsync();
        vm.NuevoCommand.Execute(null);
        vm.Codigo = "A12";
        vm.Descripcion = "Algo";

        await vm.GuardarCommand.ExecuteAsync(null);

        Assert.StartsWith("El código tiene que ser un número", vm.Error);
        Assert.True(vm.Editando);
    }

    [Fact]
    public async Task Sin_permiso_de_edicion_no_se_puede_crear()
    {
        var vm = new ArticulosViewModel(cliente, puedeDatos: false, puedeUbicacion: false, puedePrecios: false, veCostos: true);
        await vm.IniciarAsync();

        Assert.False(vm.NuevoCommand.CanExecute(null));
    }

    [Fact]
    public async Task La_tabla_de_precios_se_edita_y_la_ficha_la_usa_cuando_no_hay_margen_propio()
    {
        var tabla = new ListasPreciosViewModel(cliente, puedeEditar: true, veCostos: true);
        await tabla.IniciarAsync();
        Assert.False(tabla.GuardarCommand.CanExecute(null));

        tabla.AgregarCommand.Execute(null);
        tabla.Filas[0].MargenPublico = 300;
        tabla.Filas[0].MargenMayorista = 70;
        tabla.AgregarCommand.Execute(null);
        tabla.Filas[1].CostoDesde = 1000;
        tabla.Filas[1].MargenPublico = 200;
        tabla.Filas[1].MargenMayorista = 65;
        Assert.Equal(1650m, tabla.Filas[1].EjemploMayorista);

        await tabla.GuardarCommand.ExecuteAsync(null);
        Assert.Null(tabla.Error);
        Assert.False(tabla.Modificado);
        Assert.All(tabla.Filas, f => Assert.NotNull(f.Id));

        var vm = new ArticulosViewModel(cliente, puedeDatos: true, puedeUbicacion: true, puedePrecios: true, veCostos: true);
        await vm.IniciarAsync();
        vm.NuevoCommand.Execute(null);
        vm.Costo = 1500;
        Assert.Equal("tabla: 200 %", vm.TextoMargenPublico);
        Assert.Equal(4500m, vm.PublicoNeto);
        Assert.Equal(2475m, vm.MayoristaNeto);

        vm.Costo = 500;
        Assert.Equal(850m, vm.MayoristaNeto);

        Assert.False(vm.EsMayorista);
        vm.Lista = ArticulosViewModel.Listas.Single(l => l.Valor == "Mayorista");
        Assert.True(vm.EsMayorista);
    }

    [Fact]
    public async Task Sin_permiso_la_tabla_de_precios_es_de_solo_lectura()
    {
        var tabla = new ListasPreciosViewModel(cliente, puedeEditar: false, veCostos: true);
        await tabla.IniciarAsync();

        Assert.True(tabla.SoloLectura);
        Assert.False(tabla.AgregarCommand.CanExecute(null));
    }

    [Fact]
    public async Task La_ficha_guarda_los_datos_de_web_y_stock_y_el_listado_filtra_por_codigo_y_web()
    {
        var vm = new ArticulosViewModel(cliente, puedeDatos: true, puedeUbicacion: true, puedePrecios: true, veCostos: true);
        await vm.IniciarAsync();
        foreach (var (codigo, web) in new[] { (81_001, false), (81_002, true), (81_003, true) })
        {
            vm.NuevoCommand.Execute(null);
            Assert.Equal("Artículo nuevo", vm.TituloFicha);
            vm.Codigo = codigo.ToString();
            vm.Descripcion = $"Espejo filtro {codigo}";
            vm.PublicarWeb = web;
            vm.PermiteStockNegativo = !web;
            vm.DescripcionWeb = web ? "Espejo con regulación" : "";
            await vm.GuardarCommand.ExecuteAsync(null);
            Assert.Null(vm.Error);
        }

        Assert.Equal("81003 · Espejo filtro 81003", vm.TituloFicha);
        Assert.StartsWith("Alta: ", vm.TextoAlta);
        Assert.StartsWith("Último cambio de costo: ", vm.TextoCostoModificado);
        Assert.Equal("Espejo con regulación", vm.Ficha?.DescripcionWeb);
        Assert.False(vm.Ficha?.PermiteStockNegativo);

        vm.FiltroTexto.Texto = "espejo filtro";
        vm.FiltroCodigo.Desde = "81002";
        Assert.False(vm.FiltroCodigo.Todos);
        await vm.ActualizarCommand.ExecuteAsync(null);
        Assert.Equal(2, vm.Articulos.Count);

        vm.FiltroCodigo.Desde = "";
        Assert.True(vm.FiltroCodigo.Todos);
        vm.SoloWeb = true;
        await vm.ActualizarCommand.ExecuteAsync(null);
        Assert.All(vm.Articulos, a => Assert.True(a.PublicarWeb));
        Assert.Equal(2, vm.Articulos.Count);

        vm.FiltroAlta.Hasta = DateTime.Today.AddDays(-1);
        await vm.ActualizarCommand.ExecuteAsync(null);
        Assert.Empty(vm.Articulos);

        await vm.LimpiarFiltrosCommand.ExecuteAsync(null);
        Assert.False(vm.SoloWeb);
        Assert.Null(vm.FiltroAlta.Hasta);
        Assert.True(vm.FiltroAlta.Todos);
        Assert.Equal("", vm.FiltroTexto.Texto);
        Assert.True(vm.FiltroTexto.Todos);

        vm.FiltroCodigo.Hasta = "abc";
        await vm.ActualizarCommand.ExecuteAsync(null);
        Assert.Equal("Los códigos desde y hasta tienen que ser números.", vm.Error);
    }

    [Fact]
    public async Task Los_filtros_se_tildan_en_todos_cuando_estan_vacios_y_la_marca_se_elige_por_nombre()
    {
        var clasificaciones = new ClasificacionesViewModel(cliente);
        await clasificaciones.IniciarAsync();
        var marcas = clasificaciones.Listas.Single(l => l.Titulo == "Marcas");
        marcas.NuevoCommand.Execute(null);
        marcas.Nombre = "Fortaleza";
        await marcas.GuardarCommand.ExecuteAsync(null);

        var vm = new ArticulosViewModel(cliente, puedeDatos: true, puedeUbicacion: true, puedePrecios: true, veCostos: true);
        await vm.IniciarAsync();
        vm.NuevoCommand.Execute(null);
        vm.Codigo = "82001";
        vm.Descripcion = "Cadena 428 reforzada";
        vm.Marca = vm.Marcas.Single(m => m.Nombre == "Fortaleza");
        vm.Aplicaciones = "Motomel Blitz";
        await vm.GuardarCommand.ExecuteAsync(null);
        Assert.Null(vm.Error);

        Assert.True(vm.FiltroMarca.Todos);
        Assert.Contains("Fortaleza", vm.FiltroMarca.Nombres);
        vm.FiltroMarca.Texto = "fortaleza";
        Assert.False(vm.FiltroMarca.Todos);
        Assert.NotNull(vm.FiltroMarca.Id);
        await vm.ActualizarCommand.ExecuteAsync(null);
        Assert.All(vm.Articulos, a => Assert.Equal("Fortaleza", a.Marca));

        // La búsqueda de arriba es solo por descripción: una aplicación no encuentra nada.
        vm.FiltroTexto.Texto = "blitz";
        await vm.ActualizarCommand.ExecuteAsync(null);
        Assert.Empty(vm.Articulos);
        vm.FiltroTexto.Texto = "reforzada 428";
        await vm.ActualizarCommand.ExecuteAsync(null);
        Assert.Single(vm.Articulos);

        vm.FiltroMarca.Texto = "Fort";
        await vm.ActualizarCommand.ExecuteAsync(null);
        Assert.Equal("No hay ninguna marca que se llame \"Fort\".", vm.Error);

        vm.FiltroMarca.Todos = true;
        Assert.Equal("", vm.FiltroMarca.Texto);
        vm.FiltroTexto.Texto = "";
        Assert.True(vm.FiltroTexto.Todos);

        vm.FiltroCodigoBarras.Texto = "779";
        Assert.False(vm.FiltroCodigoBarras.Todos);
        vm.FiltroCodigoBarras.Todos = true;
        Assert.Equal("", vm.FiltroCodigoBarras.Texto);
    }
}
