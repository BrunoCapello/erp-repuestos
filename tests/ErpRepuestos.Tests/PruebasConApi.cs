using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Contratos.Clientes;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Contratos.Inventario;
using ErpRepuestos.Contratos.Ventas;
using Microsoft.AspNetCore.Hosting;

namespace ErpRepuestos.Tests;

/// <summary>Base de las pruebas contra la API real: arma artículos, clientes y comprobantes inventados.</summary>
public abstract class PruebasConApi(BaseDeDatosDePrueba bd) : IClassFixture<BaseDeDatosDePrueba>, IAsyncLifetime
{
    protected ApiDePrueba Api { get; private set; } = null!;

    protected HttpClient Admin { get; private set; } = null!;

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        Api = new ApiDePrueba(bd.CadenaConexion, Configurar);
        Admin = await Api.ComoAdminAsync();
    }

    /// <summary>Para cambiar algo del servidor, como ponerle un ARCA simulado.</summary>
    protected virtual void Configurar(IWebHostBuilder servidor)
    {
    }

    public async ValueTask DisposeAsync()
    {
        await Api.DisposeAsync();
        GC.SuppressFinalize(this);
    }

    protected static NuevoPagoDto Efectivo(decimal importe) => new("Efectivo", importe);

    /// <summary>Un cliente HTTP del administrador en modo "Negro" o "Gris".</summary>
    protected async Task<HttpClient> EnModoAsync(string modo)
    {
        const string clave = "clave-de-prueba";
        var guardar = await Admin.PutAsJsonAsync("/configuracion/claves-modo", new ClavesModoDto(clave + "Negro", clave + "Gris"), Ct);
        Assert.Equal(HttpStatusCode.OK, guardar.StatusCode);
        var respuesta = await Admin.PostAsJsonAsync("/auth/modo", new CambioModoDto(modo, clave + modo), Ct);
        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var http = Api.Fabrica.CreateClient();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            (await respuesta.Content.ReadFromJsonAsync<Token>(Ct))!.AccessToken);
        return http;
    }

    protected async Task<T> LeerAsync<T>(string ruta, HttpClient? http = null)
    {
        var respuesta = await (http ?? Admin).GetAsync(ruta, Ct);
        Assert.True(respuesta.StatusCode == HttpStatusCode.OK, $"{respuesta.StatusCode}: {await respuesta.Content.ReadAsStringAsync(Ct)}");
        return (await respuesta.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    /// <summary>POST (o PUT) que tiene que salir bien.</summary>
    protected async Task<T> EnviarAsync<T>(string ruta, object? datos, HttpClient? http = null, bool put = false)
    {
        var respuesta = put ? await (http ?? Admin).PutAsJsonAsync(ruta, datos, Ct) : await (http ?? Admin).PostAsJsonAsync(ruta, datos, Ct);
        Assert.True(respuesta.IsSuccessStatusCode, $"{respuesta.StatusCode}: {await respuesta.Content.ReadAsStringAsync(Ct)}");
        return (await respuesta.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    /// <summary>POST (o PUT) que tiene que ser rechazado con un mensaje que contenga el texto.</summary>
    protected async Task RechazaAsync(string ruta, object? datos, string texto, HttpClient? http = null, bool put = false)
    {
        var respuesta = put ? await (http ?? Admin).PutAsJsonAsync(ruta, datos, Ct) : await (http ?? Admin).PostAsJsonAsync(ruta, datos, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        Assert.Contains(texto, await respuesta.Content.ReadAsStringAsync(Ct));
    }

    protected Task<ComprobanteDto> ConfirmarAsync(NuevoComprobanteDto pedido, HttpClient? http = null) =>
        EnviarAsync<ComprobanteDto>("/comprobantes", pedido, http);

    /// <summary>Artículo con el costo y el % de la lista público (IVA 21 %). Ej. 1000 y 100: $ 2.000 + IVA = $ 2.420.</summary>
    protected Task<ArticuloDto> ArticuloAsync(string descripcion, decimal costo = 1000, decimal publico = 100, decimal impuestoInterno = 0,
        int? garantia = null, string? codigoBarras = null, string iva = "General") =>
        EnviarAsync<ArticuloDto>("/articulos", new GuardarArticuloDto(null, descripcion, null, null, null, "Pesos", costo, publico, null, iva,
            codigoBarras, null, null, 0, null, ImpuestoInterno: impuestoInterno, GarantiaMeses: garantia));

    protected async Task StockAsync(Guid articulo, decimal cantidad)
    {
        var depositos = await LeerAsync<List<DepositoDto>>("/depositos");
        await EnviarAsync<object>("/stock/ajustes", new NuevoAjusteStockDto(articulo, depositos[0].Id, "Ingreso", cantidad, "AjusteManual"));
    }

    protected Task<ClienteDto> ClienteAsync(string razonSocial, string condicion = "ConsumidorFinal", bool cuentaCorriente = false, decimal? limite = null) =>
        EnviarAsync<ClienteDto>("/clientes", new GuardarClienteDto(null, razonSocial, null, condicion == "ConsumidorFinal" ? null : "20123456786", condicion,
            null, null, null, null, null, null, "Publico", 0, 0, cuentaCorriente, limite, null));

    private sealed record Token(string AccessToken);
}
