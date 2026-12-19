using System.Net;
using System.Net.Http.Json;
using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Domain.Seguridad;

namespace ErpRepuestos.Tests;

public sealed class ArticulosPruebas(BaseDeDatosDePrueba bd) : IClassFixture<BaseDeDatosDePrueba>, IAsyncLifetime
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

    [Fact]
    public void El_precio_es_costo_mas_margen_pasado_a_pesos_y_con_iva()
    {
        var enDolares = new Articulo { Descripcion = "x", MonedaCosto = Moneda.Dolares, Costo = 10, Margen = 50 };
        var reducido = new Articulo { Descripcion = "x", Costo = 1000, Margen = 0, AlicuotaIva = AlicuotaIva.Reducida };

        Assert.Equal(15_000m, enDolares.PrecioNeto(1000));
        Assert.Equal(18_150m, enDolares.PrecioFinal(1000));
        Assert.Equal(1105m, reducido.PrecioFinal(0));
    }

    [Fact]
    public async Task Codigo_automatico_respeta_los_migrados_y_no_se_repite()
    {
        var migrado = await CrearAsync("Junta tapa de cilindro", codigo: 90210);
        var nuevo = await CrearAsync("Bujía");
        var repetido = await admin.PostAsJsonAsync("/articulos", Datos("Otro", codigo: 90210), Ct);

        Assert.Equal(90210, migrado.Codigo);
        Assert.True(nuevo.Codigo > 90210);
        Assert.Equal(HttpStatusCode.BadRequest, repetido.StatusCode);
    }

    [Fact]
    public async Task El_codigo_no_se_cambia_al_editar()
    {
        var articulo = await CrearAsync("Cadena 428");

        var cambio = await admin.PutAsJsonAsync($"/articulos/{articulo.Id}", Datos("Cadena 428", codigo: articulo.Codigo + 1000), Ct);
        var edicion = await admin.PutAsJsonAsync($"/articulos/{articulo.Id}", Datos("Cadena 428H reforzada"), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, cambio.StatusCode);
        Assert.Equal("Cadena 428H reforzada", (await edicion.Content.ReadFromJsonAsync<ArticuloDto>(Ct))!.Descripcion);
    }

    [Fact]
    public async Task Busca_por_partes_de_palabras_aplicaciones_marca_y_codigos_alternativos()
    {
        var marca = await CrearClasificacionAsync("/marcas", "Riffel");
        var pastillas = await CrearAsync("Pastillas de freno delanteras", aplicaciones: "Honda CG 150 Titan", marcaId: marca.Id,
            alternativos: ["FD-1234"]);
        await CrearAsync("Pastillas de freno traseras", aplicaciones: "Yamaha YBR 125");

        Assert.Equal([pastillas.Id], await BuscarAsync("pastil del"));
        Assert.Equal([pastillas.Id], await BuscarAsync("titan freno"));
        Assert.Equal([pastillas.Id], await BuscarAsync("riffel"));
        Assert.Equal([pastillas.Id], await BuscarAsync("fd-12"));
        Assert.Equal(pastillas.Id, (await BuscarAsync(pastillas.Codigo.ToString())).First());
        Assert.Empty(await BuscarAsync("pastillas 100%"));
    }

    [Fact]
    public async Task Un_articulo_dado_de_baja_no_aparece_salvo_que_se_pida()
    {
        var articulo = await CrearAsync("Manija de embrague discontinuada");
        await admin.PostAsync($"/articulos/{articulo.Id}/baja", null, Ct);

        Assert.Empty(await BuscarAsync("discontinuada"));
        Assert.Single(await BuscarAsync("discontinuada", "&inactivos=true"));
    }

    [Fact]
    public async Task Cambiar_el_dolar_actualiza_el_precio_de_los_articulos_en_dolares()
    {
        var articulo = await CrearAsync("Kit de transmisión importado", moneda: "Dolares", costo: 20, margen: 50);

        await admin.PostAsJsonAsync("/cotizacion-dolar", new NuevaCotizacionDto(1000), Ct);
        var antes = await admin.GetFromJsonAsync<ArticuloDto>($"/articulos/{articulo.Id}", Ct);
        await admin.PostAsJsonAsync("/cotizacion-dolar", new NuevaCotizacionDto(1200), Ct);
        var despues = await admin.GetFromJsonAsync<ArticuloDto>($"/articulos/codigo/{articulo.Codigo}", Ct);
        var historial = await admin.GetFromJsonAsync<List<CotizacionDto>>("/cotizacion-dolar/historial", Ct);

        Assert.Equal(30_000m, antes!.PrecioNeto);
        Assert.Equal(36_000m, despues!.PrecioNeto);
        Assert.Equal(1200m, despues.CotizacionDolar);
        Assert.Equal(1200m, historial![0].Valor);
        Assert.Equal("admin", historial[0].Usuario);
    }

    [Theory]
    [InlineData("", "Pesos", "General", "descripcion")]
    [InlineData("Algo", "Euros", "General", "monedaCosto")]
    [InlineData("Algo", "Pesos", "27", "alicuotaIva")]
    public async Task Valida_los_datos(string descripcion, string moneda, string iva, string campo)
    {
        var respuesta = await admin.PostAsJsonAsync("/articulos", Datos(descripcion, moneda: moneda) with { AlicuotaIva = iva }, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        Assert.Contains($"\"{campo}\"", await respuesta.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task Rubros_y_marcas_no_se_repiten_y_quedan_auditados()
    {
        var rubro = await CrearClasificacionAsync("/rubros", "Frenos");
        var repetido = await admin.PostAsJsonAsync("/rubros", new GuardarClasificacionDto("FRENOS"), Ct);
        await admin.PutAsJsonAsync($"/rubros/{rubro.Id}", new GuardarClasificacionDto("Frenos y embragues"), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, repetido.StatusCode);
        var auditoria = await admin.GetFromJsonAsync<PaginaDto<RegistroAuditoriaDto>>("/auditoria?entidad=Rubro", Ct);
        Assert.Contains(auditoria!.Items, r => r.EntidadId == rubro.Id.ToString() && r.AccionTexto == "Modificación");
    }

    [Fact]
    public async Task El_rol_consulta_ve_articulos_pero_no_los_edita_ni_cambia_el_dolar()
    {
        await admin.PostAsJsonAsync("/usuarios", new CrearUsuarioDto("gris", "Gris", RolesPredefinidos.Consulta, "1234", null), Ct);
        var http = await api.ComoAsync("gris", "1234");
        await http.PostAsJsonAsync("/auth/cambiar-clave", new { claveActual = "1234", claveNueva = "4321" }, Ct);
        http = await api.ComoAsync("gris", "4321");

        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/articulos", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.PostAsJsonAsync("/articulos", Datos("x"), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.PostAsJsonAsync("/cotizacion-dolar", new NuevaCotizacionDto(1), Ct)).StatusCode);
    }

    private static GuardarArticuloDto Datos(
        string descripcion, int? codigo = null, string moneda = "Pesos", decimal costo = 100, decimal margen = 40,
        string? aplicaciones = null, Guid? marcaId = null, IReadOnlyList<string>? alternativos = null) =>
        new(codigo, descripcion, null, null, marcaId, moneda, costo, margen, "General", null, alternativos, aplicaciones, 0, null);

    private async Task<ArticuloDto> CrearAsync(
        string descripcion, int? codigo = null, string moneda = "Pesos", decimal costo = 100, decimal margen = 40,
        string? aplicaciones = null, Guid? marcaId = null, IReadOnlyList<string>? alternativos = null)
    {
        var respuesta = await admin.PostAsJsonAsync("/articulos",
            Datos(descripcion, codigo, moneda, costo, margen, aplicaciones, marcaId, alternativos), Ct);
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        return (await respuesta.Content.ReadFromJsonAsync<ArticuloDto>(Ct))!;
    }

    private async Task<ClasificacionDto> CrearClasificacionAsync(string ruta, string nombre)
    {
        var respuesta = await admin.PostAsJsonAsync(ruta, new GuardarClasificacionDto(nombre), Ct);
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        return (await respuesta.Content.ReadFromJsonAsync<ClasificacionDto>(Ct))!;
    }

    private async Task<List<Guid>> BuscarAsync(string texto, string extra = "") =>
        (await admin.GetFromJsonAsync<PaginaDto<ArticuloResumenDto>>(
            $"/articulos?texto={Uri.EscapeDataString(texto)}{extra}", Ct))!.Items.Select(a => a.Id).ToList();
}
