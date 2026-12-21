using System.Net.Http.Json;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;
using ErpRepuestos.Contratos.Articulos;

namespace ErpRepuestos.Tests;

/// <summary>Las pantallas de consulta y ajuste de stock contra la API real (base de prueba).</summary>
public sealed class PantallaStockPruebas(BaseDeDatosDePrueba bd) : IClassFixture<BaseDeDatosDePrueba>, IAsyncLifetime
{
    private ApiDePrueba api = null!;
    private HttpClient admin = null!;
    private ClienteApi cliente = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        api = new ApiDePrueba(bd.CadenaConexion);
        admin = await api.ComoAdminAsync();
        cliente = new ClienteApi(admin);
    }

    public async ValueTask DisposeAsync() => await api.DisposeAsync();

    [Fact]
    public async Task Ajuste_por_codigo_ingreso_egreso_y_conteo_y_despues_la_consulta()
    {
        await CrearAsync(5001, "Pastilla de freno delantera", costo: 1000);

        var ajuste = new AjusteStockViewModel(cliente, cliente);
        await ajuste.IniciarAsync();
        Assert.Equal("Depósito central", ajuste.Deposito?.Nombre);
        Assert.False(ajuste.GrabarCommand.CanExecute(null));

        ajuste.Codigo = "5001";
        await ajuste.BuscarCodigoCommand.ExecuteAsync(null);
        Assert.Equal("Pastilla de freno delantera", ajuste.Articulo?.Descripcion);
        Assert.Equal(0, ajuste.StockDeposito);

        // Ingreso: a la derecha se ve cómo queda antes de grabar.
        ajuste.CantidadIngreso = 12;
        Assert.Equal(12, ajuste.NuevoStockDeposito);
        Assert.Equal(12, ajuste.NuevoStockTotal);
        await ajuste.GrabarCommand.ExecuteAsync(null);
        Assert.Null(ajuste.Error);
        Assert.Equal(12, ajuste.StockDeposito);
        Assert.Null(ajuste.CantidadIngreso);
        Assert.Contains("pasó de 0 a 12", ajuste.Mensaje);

        // Ingreso y egreso a la vez no se puede.
        ajuste.CantidadIngreso = 1;
        ajuste.CantidadEgreso = 2;
        await ajuste.GrabarCommand.ExecuteAsync(null);
        Assert.Equal("Cargá un ingreso o un egreso, no los dos a la vez.", ajuste.Error);
        ajuste.CantidadIngreso = null;
        await ajuste.GrabarCommand.ExecuteAsync(null);
        Assert.Equal(10, ajuste.StockDeposito);

        // Conteo: se contaron 7, el stock pasa a 7 y queda el movimiento de -3.
        ajuste.Solapa = AjusteStockViewModel.SolapaConteo;
        ajuste.CantidadContada = 7;
        Assert.Equal(-3, ajuste.Diferencia);
        Assert.Equal("Inventario", ajuste.MotivoConteo.Valor);
        await ajuste.GrabarCommand.ExecuteAsync(null);
        Assert.Equal(7, ajuste.StockTotal);
        Assert.Equal(3, ajuste.Movimientos.Count);
        Assert.Equal(-3, ajuste.Movimientos[0].Cantidad);

        var consulta = new ConsultaStockViewModel(cliente, cliente);
        await consulta.IniciarAsync();
        var fila = Assert.Single(consulta.Filas, f => f.Dato.Codigo == "5001");
        Assert.Equal(7, fila.Dato.Stock);
        Assert.Equal(7000m, fila.Dato.Valorizado);
    }

    [Fact]
    public async Task La_consulta_filtra_por_rango_signo_y_depósito_y_avisa_los_errores()
    {
        await CrearAsync(6001, "Con stock", costo: 10);
        await CrearAsync(6002, "Sin stock y sin costo", costo: 0);
        var ajuste = new AjusteStockViewModel(cliente, cliente);
        await ajuste.IniciarAsync();
        ajuste.Codigo = "6001";
        await ajuste.BuscarCodigoCommand.ExecuteAsync(null);
        ajuste.CantidadIngreso = 5;
        await ajuste.GrabarCommand.ExecuteAsync(null);

        var vm = new ConsultaStockViewModel(cliente, cliente);
        await vm.IniciarAsync();
        vm.FiltroCodigo.Desde = "6001";
        vm.FiltroCodigo.Hasta = "6002";
        await vm.ActualizarCommand.ExecuteAsync(null);
        Assert.Equal(["6001"], vm.Filas.Select(f => f.Dato.Codigo));
        Assert.Equal(50m, vm.Resultado?.Total);

        vm.IgualACero = true;
        await vm.ActualizarCommand.ExecuteAsync(null);
        Assert.Equal(["6001", "6002"], vm.Filas.Select(f => f.Dato.Codigo));
        Assert.True(vm.Filas[1].SinCosto);
        Assert.Contains("1 sin costo", vm.TextoResumen);

        vm.FiltroDeposito.Texto = "depósito central";
        await vm.ActualizarCommand.ExecuteAsync(null);
        Assert.Null(vm.Error);
        Assert.Equal(2, vm.Filas.Count);

        vm.FiltroDeposito.Texto = "Galpón";
        await vm.ActualizarCommand.ExecuteAsync(null);
        Assert.Equal("No existe \"Galpón\" como depósito.", vm.Error);

        vm.FiltroDeposito.Todos = true;
        vm.FiltroCodigo.Desde = "A1";
        await vm.ActualizarCommand.ExecuteAsync(null);
        Assert.Equal("Los códigos desde y hasta tienen que ser números.", vm.Error);
    }

    [Fact]
    public async Task Un_codigo_que_no_existe_se_avisa()
    {
        var ajuste = new AjusteStockViewModel(cliente, cliente);
        await ajuste.IniciarAsync();
        ajuste.Codigo = "99999";

        await ajuste.BuscarCodigoCommand.ExecuteAsync(null);

        Assert.Equal("No hay ningún artículo activo con el código 99999.", ajuste.Error);
        Assert.Null(ajuste.Articulo);
    }

    private async Task CrearAsync(int codigo, string descripcion, decimal costo)
    {
        var respuesta = await admin.PostAsJsonAsync("/articulos", new GuardarArticuloDto(
            codigo.ToString(), descripcion, null, null, null, "Pesos", costo, null, null, "General", null, null, null, 0, null), Ct);
        respuesta.EnsureSuccessStatusCode();
    }
}
