using System.Net;
using System.Net.Http.Json;
using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Contratos.Inventario;
using ErpRepuestos.Domain.Seguridad;

namespace ErpRepuestos.Tests;

public sealed class StockPruebas(BaseDeDatosDePrueba bd) : IClassFixture<BaseDeDatosDePrueba>, IAsyncLifetime
{
    private ApiDePrueba api = null!;
    private HttpClient admin = null!;
    private Guid deposito;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        api = new ApiDePrueba(bd.CadenaConexion);
        admin = await api.ComoAdminAsync();
        deposito = (await admin.GetFromJsonAsync<List<DepositoDto>>("/depositos", Ct))!.First().Id;
    }

    public async ValueTask DisposeAsync() => await api.DisposeAsync();

    [Fact]
    public async Task Un_articulo_sin_movimientos_tiene_stock_cero_en_cada_deposito()
    {
        var articulo = await CrearAsync("Sin movimientos", "1001");

        var detalle = await admin.GetFromJsonAsync<StockArticuloDetalleDto>($"/stock/articulo/{articulo.Id}", Ct);

        Assert.Equal(0, detalle!.Total);
        Assert.Equal(deposito, Assert.Single(detalle.Depositos).DepositoId);
    }

    [Fact]
    public async Task Ingreso_egreso_y_conteo_cambian_el_stock_y_dejan_el_movimiento()
    {
        var articulo = await CrearAsync("Cámara de prueba", "1002");

        var ingreso = await AjustarAsync(articulo.Id, "Ingreso", 10, "AjusteManual");
        var egreso = await AjustarAsync(articulo.Id, "Egreso", 2.5m, "AjusteManual");
        var conteo = await AjustarAsync(articulo.Id, "Conteo", 6, "Inventario", "Conteo de fin de año");

        Assert.Equal(10, (await Leer(ingreso)).Total);
        Assert.Equal(7.5m, (await Leer(egreso)).Total);
        Assert.Equal(6, (await Leer(conteo)).Total);

        var movimientos = await admin.GetFromJsonAsync<List<MovimientoStockDto>>($"/stock/articulo/{articulo.Id}/movimientos", Ct);
        Assert.Equal(3, movimientos!.Count);
        var ultimo = movimientos[0];
        Assert.Equal(("Conteo", "Inventario", -1.5m, 7.5m, 6m), (ultimo.Tipo, ultimo.Motivo, ultimo.Cantidad, ultimo.StockAnterior, ultimo.StockNuevo));
        Assert.Equal("Conteo de fin de año", ultimo.Observaciones);
        Assert.Equal("admin", ultimo.Usuario);
    }

    [Fact]
    public async Task No_deja_stock_negativo_si_el_articulo_no_lo_permite()
    {
        var permite = await CrearAsync("Permite negativo", "1003");
        var noPermite = await CrearAsync("No permite negativo", "1004", permiteNegativo: false);

        Assert.Equal(-3, (await Leer(await AjustarAsync(permite.Id, "Egreso", 3, "AjusteManual"))).Total);
        var rechazado = await AjustarAsync(noPermite.Id, "Egreso", 3, "AjusteManual");

        Assert.Equal(HttpStatusCode.BadRequest, rechazado.StatusCode);
        Assert.Contains("no permite stock negativo", await rechazado.Content.ReadAsStringAsync(Ct));
    }

    [Theory]
    [InlineData("Ingreso", 0, "AjusteManual")]
    [InlineData("Egreso", -1, "AjusteManual")]
    [InlineData("Conteo", -1, "Inventario")]
    [InlineData("Ingreso", 1.0001, "AjusteManual")]
    [InlineData("Otro", 1, "AjusteManual")]
    [InlineData("Ingreso", 1, "Robo")]
    [InlineData("Conteo", 0, "Inventario")] // igual al actual (cero): no hay nada que ajustar
    public async Task Rechaza_ajustes_invalidos(string tipo, decimal cantidad, string motivo)
    {
        var articulo = await CrearAsync($"Inválido {tipo} {cantidad} {motivo}");

        var respuesta = await AjustarAsync(articulo.Id, tipo, cantidad, motivo);

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
    }

    [Fact]
    public async Task Ajustes_simultaneos_no_pierden_unidades()
    {
        var articulo = await CrearAsync("Concurrencia", "1005");

        var respuestas = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => AjustarAsync(articulo.Id, "Ingreso", 1, "AjusteManual")));

        Assert.All(respuestas, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        var detalle = await admin.GetFromJsonAsync<StockArticuloDetalleDto>($"/stock/articulo/{articulo.Id}", Ct);
        Assert.Equal(8, detalle!.Total);
    }

    [Fact]
    public async Task La_consulta_filtra_por_signo_y_valoriza_al_costo_en_pesos()
    {
        await admin.PostAsJsonAsync("/cotizacion-dolar", new NuevaCotizacionDto(1000), Ct);
        var pesos = await CrearAsync("Valorizado pesos", "2001", costo: 50);
        var dolares = await CrearAsync("Valorizado dólares", "2002", costo: 2, moneda: "Dolares");
        var negativo = await CrearAsync("Valorizado negativo", "2003", costo: 10);
        await CrearAsync("Valorizado cero", "2004", costo: 10);
        await AjustarAsync(pesos.Id, "Ingreso", 4, "AjusteManual");
        await AjustarAsync(dolares.Id, "Ingreso", 3, "AjusteManual");
        await AjustarAsync(negativo.Id, "Egreso", 1, "AjusteManual");

        var mayores = await ConsultarAsync("codigoDesde=2001&codigoHasta=2004&mayorACero=true");
        Assert.Equal(["2001", "2002"], mayores.Items.Select(i => i.Codigo));
        Assert.Equal(2000m, mayores.Items[1].CostoUnitario);
        Assert.Equal(200m + 6000m, mayores.Total);

        var otros = await ConsultarAsync("codigoDesde=2001&codigoHasta=2004&menorACero=true&igualACero=true");
        Assert.Equal(["2003", "2004"], otros.Items.Select(i => i.Codigo));
        Assert.Equal(-10m, otros.Total);

        var todos = await ConsultarAsync($"codigoDesde=2001&codigoHasta=2004&deposito={deposito}");
        Assert.Equal(4, todos.Items.Count);

        // Cada ajuste guarda solo el costo en pesos del momento, para valorizar la diferencia.
        var movimiento = (await admin.GetFromJsonAsync<List<MovimientoStockDto>>($"/stock/articulo/{dolares.Id}/movimientos", Ct))!.Single();
        Assert.Equal(2000m, movimiento.CostoUnitario);
    }

    [Fact]
    public async Task Consulta_puede_ver_stock_pero_no_ajustarlo()
    {
        var articulo = await CrearAsync("Permisos", "3001");
        await admin.PostAsJsonAsync("/usuarios", new CrearUsuarioDto("gris", "Gris", RolesPredefinidos.Consulta, "1234", null), Ct);
        var http = await api.ComoAsync("gris", "1234");
        await http.PostAsJsonAsync("/auth/cambiar-clave", new { claveActual = "1234", claveNueva = "4321" }, Ct);
        http = await api.ComoAsync("gris", "4321");

        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/stock", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.PostAsJsonAsync("/stock/ajustes",
            new NuevoAjusteStockDto(articulo.Id, deposito, "Ingreso", 1, "AjusteManual"), Ct)).StatusCode);
    }

    private Task<HttpResponseMessage> AjustarAsync(Guid articulo, string tipo, decimal cantidad, string motivo, string? obs = null) =>
        admin.PostAsJsonAsync("/stock/ajustes", new NuevoAjusteStockDto(articulo, deposito, tipo, cantidad, motivo, obs), Ct);

    private static async Task<StockArticuloDetalleDto> Leer(HttpResponseMessage respuesta)
    {
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        return (await respuesta.Content.ReadFromJsonAsync<StockArticuloDetalleDto>(Ct))!;
    }

    private async Task<ConsultaStockDto> ConsultarAsync(string query) =>
        (await admin.GetFromJsonAsync<ConsultaStockDto>($"/stock?{query}", Ct))!;

    private async Task<ArticuloDto> CrearAsync(
        string descripcion, string? codigo = null, decimal costo = 100, string moneda = "Pesos", bool permiteNegativo = true)
    {
        var respuesta = await admin.PostAsJsonAsync("/articulos", new GuardarArticuloDto(
            codigo, descripcion, null, null, null, moneda, costo, null, null, "General", null, null, null, 0, null,
            PermiteStockNegativo: permiteNegativo), Ct);
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        return (await respuesta.Content.ReadFromJsonAsync<ArticuloDto>(Ct))!;
    }
}
