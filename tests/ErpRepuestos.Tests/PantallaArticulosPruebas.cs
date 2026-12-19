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
        marcas.Nombre = "Vini";
        await marcas.AgregarCommand.ExecuteAsync(null);
        Assert.Null(marcas.Error);

        var cotizacion = new CotizacionViewModel(cliente);
        await cotizacion.IniciarAsync();
        cotizacion.NuevoValor = 1000;
        await cotizacion.GuardarCommand.ExecuteAsync(null);
        Assert.Equal(1000m, cotizacion.Vigente?.Valor);

        var vm = new ArticulosViewModel(cliente, puedeEditar: true);
        await vm.IniciarAsync();
        vm.NuevoCommand.Execute(null);
        vm.Descripcion = "Cubierta trasera 90/90-18";
        vm.Marca = vm.Marcas.Single(m => m.Nombre == "Vini");
        vm.MonedaCosto = ArticulosViewModel.Monedas.Single(m => m.Valor == "Dolares");
        vm.Costo = 20;
        vm.Margen = 50;
        vm.Aplicaciones = "Honda CG Titan, Wave";
        vm.CodigosAlternativos = "VN-9018, 909018";

        // La vista previa usa la misma cuenta que el servidor: 20 USD + 50 % × 1000 = 30.000 + 21 % IVA.
        Assert.Equal(30_000m, vm.PrecioNeto);
        Assert.Equal(36_300m, vm.PrecioFinal);

        await vm.GuardarCommand.ExecuteAsync(null);
        Assert.Null(vm.Error);
        Assert.False(vm.Editando);
        Assert.Equal(36_300m, vm.Ficha?.PrecioFinal);
        Assert.Equal(["VN-9018", "909018"], vm.Ficha?.CodigosAlternativos);

        vm.Busqueda = "wave cubierta";
        await vm.BuscarCommand.ExecuteAsync(null);
        var encontrado = Assert.Single(vm.Articulos);
        Assert.Equal("Vini", encontrado.Marca);

        vm.EditarCommand.Execute(null);
        vm.Margen = 60;
        await vm.GuardarCommand.ExecuteAsync(null);
        Assert.Equal(32_000m, vm.Ficha?.PrecioNeto);
    }

    [Fact]
    public async Task Un_codigo_no_numerico_se_avisa_sin_llamar_al_servidor()
    {
        var vm = new ArticulosViewModel(cliente, puedeEditar: true);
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
        var vm = new ArticulosViewModel(cliente, puedeEditar: false);
        await vm.IniciarAsync();

        Assert.False(vm.NuevoCommand.CanExecute(null));
    }
}
