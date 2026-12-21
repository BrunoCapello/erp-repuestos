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
        var tabla = new TablaPrecios([], 1000);
        var enDolares = new Articulo { Descripcion = "x", MonedaCosto = Moneda.Dolares, Costo = 10, MargenPublico = 50 };
        var reducido = new Articulo { Descripcion = "x", Costo = 1000, MargenPublico = 0, AlicuotaIva = AlicuotaIva.Reducida };

        Assert.Equal(15_000m, tabla.PrecioNeto(enDolares, ListaPrecio.Publico));
        Assert.Equal(18_150m, tabla.PrecioFinal(enDolares, ListaPrecio.Publico));
        Assert.Equal(1105m, tabla.PrecioFinal(reducido, ListaPrecio.Publico));
    }

    [Fact]
    public void La_lista_de_mecanicos_usa_su_tramo_o_el_margen_propio()
    {
        var tabla = new TablaPrecios([new TramoPrecio { CostoDesde = 0, MargenPublico = 100, MargenMayorista = 50, MargenMecanicos = 80 }], 1000);
        var tramo = new Articulo { Descripcion = "x", Costo = 100 };
        var propio = new Articulo { Descripcion = "x", Costo = 100, MargenMecanicos = 60, MargenMayorista = 40 };

        Assert.Equal(180m, tabla.PrecioNeto(tramo, ListaPrecio.Mecanicos));
        Assert.Equal(160m, tabla.PrecioNeto(propio, ListaPrecio.Mecanicos));
        Assert.Equal(140m, tabla.PrecioNeto(propio, ListaPrecio.Mayorista));
    }

    [Theory]
    [InlineData(50, 300, 70)] // menor al primer tramo: usa el primero
    [InlineData(100, 300, 70)]
    [InlineData(999.99, 300, 70)]
    [InlineData(1000, 200, 65)]
    [InlineData(10_000, 150, 60)]
    [InlineData(80_000, 80, 55)]
    public void El_porcentaje_sale_del_tramo_del_costo(decimal costo, decimal publico, decimal mayorista)
    {
        var tabla = new TablaPrecios(
        [
            new TramoPrecio { CostoDesde = 50_000, MargenPublico = 80, MargenMayorista = 55 },
            new TramoPrecio { CostoDesde = 100, MargenPublico = 300, MargenMayorista = 70 },
            new TramoPrecio { CostoDesde = 10_000, MargenPublico = 150, MargenMayorista = 60 },
            new TramoPrecio { CostoDesde = 1000, MargenPublico = 200, MargenMayorista = 65 },
        ], 0);
        var articulo = new Articulo { Descripcion = "x", Costo = costo };

        Assert.Equal(publico, tabla.Margen(articulo, ListaPrecio.Publico));
        Assert.Equal(mayorista, tabla.Margen(articulo, ListaPrecio.Mayorista));
    }

    [Fact]
    public void El_tramo_de_un_costo_en_dolares_se_busca_en_pesos_y_el_margen_propio_gana()
    {
        var tabla = new TablaPrecios(
        [
            new TramoPrecio { CostoDesde = 0, MargenPublico = 300, MargenMayorista = 70 },
            new TramoPrecio { CostoDesde = 10_000, MargenPublico = 150, MargenMayorista = 60 },
        ], 1000);
        var importado = new Articulo { Descripcion = "x", MonedaCosto = Moneda.Dolares, Costo = 20 };
        var conExcepcion = new Articulo { Descripcion = "x", Costo = 100, MargenMayorista = 10 };

        Assert.Equal(50_000m, tabla.PrecioNeto(importado, ListaPrecio.Publico)); // 20 USD = $20.000, tramo de 10.000: +150 %
        Assert.Equal(400m, tabla.PrecioNeto(conExcepcion, ListaPrecio.Publico));
        Assert.Equal(110m, tabla.PrecioNeto(conExcepcion, ListaPrecio.Mayorista));
    }

    [Fact]
    public async Task Codigo_automatico_respeta_los_migrados_y_no_se_repite()
    {
        var migrado = await CrearAsync("Junta tapa de cilindro", codigo: "90210");
        var nuevo = await CrearAsync("Bujía");
        var repetido = await admin.PostAsJsonAsync("/articulos", Datos("Otro", codigo: "90210"), Ct);

        Assert.Equal("90210", migrado.Codigo);
        Assert.True(long.Parse(nuevo.Codigo) > 90210);
        Assert.Equal(HttpStatusCode.BadRequest, repetido.StatusCode);
    }

    [Fact]
    public async Task El_codigo_no_se_cambia_al_editar()
    {
        var articulo = await CrearAsync("Cadena 428");

        var cambio = await admin.PutAsJsonAsync($"/articulos/{articulo.Id}", Datos("Cadena 428", codigo: (long.Parse(articulo.Codigo) + 1000).ToString()), Ct);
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

        Assert.Equal(30_000m, antes!.Precios.PublicoNeto);
        Assert.Equal(36_000m, despues!.Precios.PublicoNeto);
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
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/tramos-precio", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.PutAsJsonAsync("/tramos-precio", new GuardarTramosDto([]), Ct)).StatusCode);
    }

    [Fact]
    public async Task La_tabla_de_precios_se_guarda_entera_y_cambia_los_precios()
    {
        var sinMargen = (await (await admin.PostAsJsonAsync("/articulos",
            Datos("Cable de embrague", costo: 2000) with { MargenPublico = null }, Ct)).Content.ReadFromJsonAsync<ArticuloDto>(Ct))!;
        Assert.Equal(2000m, sinMargen.Precios.PublicoNeto); // sin tramos se vende al costo

        var guardar = await admin.PutAsJsonAsync("/tramos-precio", new GuardarTramosDto(
        [
            new(null, 1000, 200, 65),
            new(null, 0, 300, 70),
        ]), Ct);
        var tramos = (await guardar.Content.ReadFromJsonAsync<List<TramoPrecioDto>>(Ct))!;
        Assert.Equal([0m, 1000m], tramos.Select(t => t.CostoDesde));

        var conTabla = (await admin.GetFromJsonAsync<ArticuloDto>($"/articulos/{sinMargen.Id}", Ct))!;
        Assert.Equal(new PreciosDto(200, 6000, 7260, 65, 3300, 3993, 0, 2000, 2420), conTabla.Precios);

        // Se cambia un porcentaje y se quita el otro tramo: queda uno solo para todos los costos.
        await admin.PutAsJsonAsync("/tramos-precio", new GuardarTramosDto([new(tramos[1].Id, 1000, 250, 65)]), Ct);
        Assert.Single((await admin.GetFromJsonAsync<List<TramoPrecioDto>>("/tramos-precio", Ct))!);
        Assert.Equal(7000m, (await admin.GetFromJsonAsync<ArticuloDto>($"/articulos/{sinMargen.Id}", Ct))!.Precios.PublicoNeto);

        var auditoria = await admin.GetFromJsonAsync<PaginaDto<RegistroAuditoriaDto>>("/auditoria?entidad=TramoPrecio", Ct);
        Assert.Contains(auditoria!.Items, r => r.EntidadId == tramos[0].Id.ToString() && r.AccionTexto == "Baja");
    }

    [Theory]
    [InlineData(-1, 10, 10)]
    [InlineData(0, -101, 10)]
    [InlineData(0, 10, 10_001)]
    public async Task Valida_los_tramos(decimal desde, decimal publico, decimal mayorista)
    {
        var respuesta = await admin.PutAsJsonAsync("/tramos-precio", new GuardarTramosDto([new(null, desde, publico, mayorista)]), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
    }

    [Fact]
    public async Task No_se_repite_el_inicio_de_un_tramo()
    {
        var respuesta = await admin.PutAsJsonAsync("/tramos-precio", new GuardarTramosDto([new(null, 500, 10, 5), new(null, 500, 20, 5)]), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        Assert.Contains("500", await respuesta.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task Filtra_por_rango_de_codigo_fecha_de_alta_y_publicados_en_la_web()
    {
        await CrearAsync("Rango uno", codigo: "70001");
        var dos = await CrearAsync("Rango dos", codigo: "70002");
        await CrearAsync("Rango tres", codigo: "70003");
        var web = await admin.PutAsJsonAsync($"/articulos/{dos.Id}",
            Datos("Rango dos", codigo: "70002") with { PublicarWeb = true, DestacadoWeb = true, DescripcionWeb = "Texto para la web" }, Ct);
        Assert.Equal(HttpStatusCode.OK, web.StatusCode);

        Assert.Equal(2, (await BuscarAsync("rango", "&codigoDesde=70002&codigoHasta=70003")).Count);
        Assert.Equal([dos.Id], await BuscarAsync("rango", "&soloWeb=true"));
        Assert.Equal([dos.Id], await BuscarAsync("", "&descripcion=dos%20rango"));

        var hoy = DateTimeOffset.UtcNow;
        var desde = Uri.EscapeDataString(hoy.AddHours(-1).ToString("O"));
        var hasta = Uri.EscapeDataString(hoy.AddHours(1).ToString("O"));
        var ayer = Uri.EscapeDataString(hoy.AddDays(-1).ToString("O"));
        Assert.Equal(3, (await BuscarAsync("rango", $"&altaDesde={desde}&altaHasta={hasta}")).Count);
        Assert.Empty(await BuscarAsync("rango", $"&altaHasta={ayer}"));

        var ficha = await admin.GetFromJsonAsync<ArticuloDto>($"/articulos/{dos.Id}", Ct);
        Assert.True(ficha!.PublicarWeb);
        Assert.True(ficha.DestacadoWeb);
        Assert.Equal("Texto para la web", ficha.DescripcionWeb);
        Assert.True(ficha.CreadoEn > hoy.AddHours(-1));
    }

    [Fact]
    public async Task Guarda_si_permite_stock_negativo_y_por_defecto_si()
    {
        var articulo = await CrearAsync("Stock negativo");
        Assert.True(articulo.PermiteStockNegativo);

        var respuesta = await admin.PutAsJsonAsync($"/articulos/{articulo.Id}",
            Datos("Stock negativo", codigo: articulo.Codigo) with { PermiteStockNegativo = false }, Ct);
        var editado = await respuesta.Content.ReadFromJsonAsync<ArticuloDto>(Ct);
        Assert.False(editado!.PermiteStockNegativo);
    }

    [Fact]
    public async Task La_fecha_de_cambio_de_costo_solo_se_mueve_si_cambia_el_costo()
    {
        var articulo = await CrearAsync("Fecha de costo", costo: 100);
        Assert.NotNull(articulo.CostoModificadoEn);

        var sinCambio = await (await admin.PutAsJsonAsync($"/articulos/{articulo.Id}",
            Datos("Fecha de costo editada", codigo: articulo.Codigo, costo: 100), Ct)).Content.ReadFromJsonAsync<ArticuloDto>(Ct);
        Assert.Equal(articulo.CostoModificadoEn, sinCambio!.CostoModificadoEn);

        var conCambio = await (await admin.PutAsJsonAsync($"/articulos/{articulo.Id}",
            Datos("Fecha de costo editada", codigo: articulo.Codigo, costo: 120), Ct)).Content.ReadFromJsonAsync<ArticuloDto>(Ct);
        Assert.True(conCambio!.CostoModificadoEn > articulo.CostoModificadoEn);
    }

    [Fact]
    public async Task Guarda_descuento_maximo_por_lista_y_descuento_comercial()
    {
        var datos = Datos("Kit de arrastre") with
        {
            DescuentoMaximoPublico = 17,
            DescuentoMaximoMayorista = 3,
            DescuentoComercial = 10,
        };
        var respuesta = await admin.PostAsJsonAsync("/articulos", datos, Ct);
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        var creado = (await respuesta.Content.ReadFromJsonAsync<ArticuloDto>(Ct))!;

        var leido = (await admin.GetFromJsonAsync<ArticuloDto>($"/articulos/{creado.Id}", Ct))!;
        Assert.Equal(17m, leido.DescuentoMaximoPublico);
        Assert.Equal(3m, leido.DescuentoMaximoMayorista);
        Assert.Null(leido.DescuentoMaximoMecanicos);
        Assert.Equal(10m, leido.DescuentoComercial);
        Assert.Null(leido.CostoPromedio);

        var fueraDeRango = await admin.PutAsJsonAsync($"/articulos/{creado.Id}", datos with { Codigo = creado.Codigo, DescuentoMaximoMecanicos = 120 }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, fueraDeRango.StatusCode);
    }

    [Fact]
    public void El_descuento_maximo_depende_de_la_lista()
    {
        var articulo = new Articulo { Descripcion = "x", DescuentoMaximoPublico = 17, DescuentoMaximoMayorista = 3 };

        Assert.Equal(17m, articulo.DescuentoMaximo(ListaPrecio.Publico));
        Assert.Equal(3m, articulo.DescuentoMaximo(ListaPrecio.Mayorista));
        Assert.Null(articulo.DescuentoMaximo(ListaPrecio.Mecanicos));
    }

    private static GuardarArticuloDto Datos(
        string descripcion, string? codigo = null, string moneda = "Pesos", decimal costo = 100, decimal margen = 40,
        string? aplicaciones = null, Guid? marcaId = null, IReadOnlyList<string>? alternativos = null) =>
        new(codigo, descripcion, null, null, marcaId, moneda, costo, margen, null, "General", null, alternativos, aplicaciones, 0, null);

    private async Task<ArticuloDto> CrearAsync(
        string descripcion, string? codigo = null, string moneda = "Pesos", decimal costo = 100, decimal margen = 40,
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
