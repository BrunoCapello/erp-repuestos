using System.Net;
using System.Net.Http.Json;
using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;
using ErpRepuestos.Infrastructure.Articulos;

namespace ErpRepuestos.Tests;

public sealed class ActualizacionCostosPruebas(BaseDeDatosDePrueba bd) : IClassFixture<BaseDeDatosDePrueba>, IAsyncLifetime
{
    private ApiDePrueba api = null!;
    private HttpClient admin = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        api = new ApiDePrueba(bd.CadenaConexion);
        admin = await api.ComoAdminAsync();
    }

    public async ValueTask DisposeAsync() => await api.DisposeAsync();

    [Theory]
    [InlineData(1000, 10, 0.01, 1100)]
    [InlineData(1234.56, 7.5, 1, 1327)]
    [InlineData(1234.56, 7.5, 10, 1330)]
    [InlineData(1234.56, 7.5, 100, 1300)]
    [InlineData(12.34, -10, 0.01, 11.11)]
    [InlineData(1250, 0.4, 10, 1260)] // 1255 exacto: los medios van hacia arriba
    public void Aplica_el_porcentaje_y_redondea(decimal costo, decimal porcentaje, decimal redondeo, decimal esperado) =>
        Assert.Equal(esperado, ServicioActualizacionCostos.CostoNuevo(costo, porcentaje, redondeo));

    [Fact]
    public async Task Vista_previa_no_cambia_nada_y_aplicar_actualiza_solo_los_filtrados()
    {
        var marca = await CrearMarcaAsync("Marca aumentada");
        var otra = await CrearMarcaAsync("Marca sin cambios");
        var enPesos = await CrearAsync("Filtro de aire", marca.Id, "Pesos", 1000);
        var enDolares = await CrearAsync("Filtro de aceite importado", marca.Id, "Dolares", 4.5m);
        var deOtraMarca = await CrearAsync("Filtro de nafta", otra.Id, "Pesos", 1000);
        var dadoDeBaja = await CrearAsync("Filtro discontinuado", marca.Id, "Pesos", 1000);
        await admin.PostAsync($"/articulos/{dadoDeBaja.Id}/baja", null, Ct);

        var pedido = new ActualizacionCostosDto(null, null, marca.Id, null, 10, 0.01m);
        var previa = await admin.PostAsJsonAsync("/articulos/actualizacion-costos/vista-previa", pedido, Ct);
        var vista = (await previa.Content.ReadFromJsonAsync<VistaPreviaCostosDto>(Ct))!;

        Assert.Equal(2, vista.Cantidad);
        Assert.Contains(vista.Muestra, c => c.Id == enDolares.Id && c.CostoActual == 4.5m && c.CostoNuevo == 4.95m);
        Assert.Equal(1000m, await CostoAsync(enPesos.Id));

        var aplicar = await admin.PostAsJsonAsync("/articulos/actualizacion-costos", pedido, Ct);
        var resultado = (await aplicar.Content.ReadFromJsonAsync<ResultadoActualizacionCostosDto>(Ct))!;

        Assert.Equal(2, resultado.Actualizados);
        Assert.Equal(1100m, await CostoAsync(enPesos.Id));
        Assert.Equal(4.95m, await CostoAsync(enDolares.Id));
        Assert.Equal(1000m, await CostoAsync(deOtraMarca.Id));
        Assert.Equal(1000m, await CostoAsync(dadoDeBaja.Id));

        // El cambio de cada artículo queda en la auditoría con el costo anterior.
        var auditoria = await admin.GetFromJsonAsync<PaginaDto<RegistroAuditoriaDto>>(
            "/auditoria?entidad=Articulo&tamano=200", Ct);
        Assert.Contains(auditoria!.Items, r => r.EntidadId == enPesos.Id.ToString()
            && r.Cambios.Any(c => c.Campo == "Costo" && c.Antes!.StartsWith("1000") && c.Despues!.StartsWith("1100")));
    }

    [Fact]
    public async Task Filtra_por_moneda()
    {
        var marca = await CrearMarcaAsync("Marca mixta");
        await CrearAsync("Cubierta nacional", marca.Id, "Pesos", 50_000);
        var importada = await CrearAsync("Cubierta importada", marca.Id, "Dolares", 80);

        var respuesta = await admin.PostAsJsonAsync("/articulos/actualizacion-costos",
            new ActualizacionCostosDto(null, null, marca.Id, "Dolares", 5, 1), Ct);

        Assert.Equal(1, (await respuesta.Content.ReadFromJsonAsync<ResultadoActualizacionCostosDto>(Ct))!.Actualizados);
        Assert.Equal(84m, await CostoAsync(importada.Id));
    }

    [Fact]
    public async Task Pantalla_pide_vista_previa_y_confirmacion_antes_de_aplicar()
    {
        var marca = await CrearMarcaAsync("Marca pantalla");
        var articulo = await CrearAsync("Corona 428x43", marca.Id, "Pesos", 8000);
        var vm = new ActualizacionCostosViewModel(new ClienteApi(admin));
        await vm.IniciarAsync();

        vm.Marca = vm.Marcas.Single(m => m.Nombre == "Marca pantalla");
        Assert.False(vm.VistaPreviaCommand.CanExecute(null));
        vm.Porcentaje = 12.5m;
        vm.Redondeo = ActualizacionCostosViewModel.Redondeos.Single(r => r.Valor == 100);
        Assert.False(vm.AplicarCommand.CanExecute(null));

        await vm.VistaPreviaCommand.ExecuteAsync(null);
        Assert.Equal(1, vm.Cantidad);
        Assert.Equal(9000m, vm.Muestra.Single().CostoNuevo);

        // Cambiar un dato descarta la vista previa: hay que volver a mirarla.
        vm.Porcentaje = 12.6m;
        Assert.False(vm.AplicarCommand.CanExecute(null));
        vm.Porcentaje = 12.5m;
        await vm.VistaPreviaCommand.ExecuteAsync(null);

        vm.AplicarCommand.Execute(null);
        Assert.True(vm.Confirmando);
        Assert.Equal(8000m, await CostoAsync(articulo.Id));

        await vm.ConfirmarCommand.ExecuteAsync(null);
        Assert.Null(vm.Error);
        Assert.False(vm.HayVistaPrevia);
        Assert.Contains("1 artículo", vm.Mensaje);
        Assert.Equal(9000m, await CostoAsync(articulo.Id));
    }

    [Theory]
    [InlineData(0, 1, null, "porcentaje")]
    [InlineData(-100, 1, null, "porcentaje")]
    [InlineData(10, 5, null, "redondearA")]
    [InlineData(10, 1, "Euros", "monedaCosto")]
    public async Task Valida_el_pedido(decimal porcentaje, decimal redondeo, string? moneda, string campo)
    {
        var respuesta = await admin.PostAsJsonAsync("/articulos/actualizacion-costos/vista-previa",
            new ActualizacionCostosDto(null, null, null, moneda, porcentaje, redondeo), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        Assert.Contains($"\"{campo}\"", await respuesta.Content.ReadAsStringAsync(Ct));
    }

    private async Task<decimal> CostoAsync(Guid id) =>
        (await admin.GetFromJsonAsync<ArticuloDto>($"/articulos/{id}", Ct))!.Costo!.Value;

    private async Task<ClasificacionDto> CrearMarcaAsync(string nombre)
    {
        var respuesta = await admin.PostAsJsonAsync("/marcas", new GuardarClasificacionDto(nombre), Ct);
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        return (await respuesta.Content.ReadFromJsonAsync<ClasificacionDto>(Ct))!;
    }

    private async Task<ArticuloDto> CrearAsync(string descripcion, Guid marcaId, string moneda, decimal costo)
    {
        var respuesta = await admin.PostAsJsonAsync("/articulos",
            new GuardarArticuloDto(null, descripcion, null, null, marcaId, moneda, costo, 40, null, "General", null, null, null, 0, null), Ct);
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        return (await respuesta.Content.ReadFromJsonAsync<ArticuloDto>(Ct))!;
    }
}
