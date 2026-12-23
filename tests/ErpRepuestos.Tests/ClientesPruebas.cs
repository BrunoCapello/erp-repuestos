using System.Net;
using System.Net.Http.Json;
using ErpRepuestos.Contratos.Clientes;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Domain.Clientes;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Infrastructure.Clientes;

namespace ErpRepuestos.Tests;

/// <summary>Maestro de clientes, con datos inventados (los CUIT son de ejemplo, con verificador correcto).</summary>
public sealed class ClientesPruebas(BaseDeDatosDePrueba bd) : IClassFixture<BaseDeDatosDePrueba>, IAsyncLifetime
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
    [InlineData("20-12345678-6", true)]
    [InlineData("30712345671", true)]
    [InlineData("20123456787", false)]
    [InlineData("2012345678", false)]
    public void Valida_el_digito_verificador_del_cuit(string cuit, bool valido) =>
        Assert.Equal(valido, ServicioClientes.CuitValido(ServicioClientes.NormalizarCuit(cuit)!));

    [Fact]
    public void El_coeficiente_aplica_descuento_y_recargo()
    {
        var cliente = new Cliente { RazonSocial = "x", Descuento = 15, Recargo = 3 };
        Assert.Equal(0.8755m, cliente.Coeficiente);
    }

    [Fact]
    public async Task Codigo_automatico_y_los_ceros_adelante_se_respetan()
    {
        var conCero = await CrearAsync("Taller con cero", codigo: "0944");
        var sinCero = await CrearAsync("Taller sin cero", codigo: "944");
        var nuevo = await CrearAsync("Cliente nuevo");
        var repetido = await admin.PostAsJsonAsync("/clientes", Datos("Otro", codigo: "0944"), Ct);

        Assert.Equal(("0944", "944"), (conCero.Codigo, sinCero.Codigo));
        Assert.True(long.Parse(nuevo.Codigo) > 944);
        Assert.Equal(HttpStatusCode.BadRequest, repetido.StatusCode);
        Assert.Equal("Taller con cero", (await admin.GetFromJsonAsync<ClienteDto>("/clientes/codigo/0944", Ct))!.RazonSocial);
        Assert.Equal("Taller sin cero", (await admin.GetFromJsonAsync<ClienteDto>("/clientes/codigo/944", Ct))!.RazonSocial);
    }

    [Fact]
    public async Task Valida_cuit_condicion_de_iva_lista_y_porcentajes()
    {
        async Task<HttpStatusCode> Estado(GuardarClienteDto d) => (await admin.PostAsJsonAsync("/clientes", d, Ct)).StatusCode;

        Assert.Equal(HttpStatusCode.BadRequest, await Estado(Datos("Sin CUIT", condicion: "ResponsableInscripto", cuit: null)));
        Assert.Equal(HttpStatusCode.BadRequest, await Estado(Datos("CUIT mal", cuit: "20-12345678-7")));
        Assert.Equal(HttpStatusCode.BadRequest, await Estado(Datos("Lista rara", lista: "Otra")));
        Assert.Equal(HttpStatusCode.BadRequest, await Estado(Datos("Descuento", descuento: 120)));
        Assert.Equal(HttpStatusCode.Created, await Estado(Datos("Consumidor final", condicion: "ConsumidorFinal", cuit: null)));

        var guardado = await CrearAsync("Con guiones", cuit: "30-71234567-1");
        Assert.Equal("30712345671", guardado.Cuit);
    }

    [Fact]
    public async Task Busca_por_razon_social_cuit_y_codigo_y_filtra_por_lista()
    {
        var taller = await CrearAsync("Motos del Oeste Repuestos", cuit: "27333333339", lista: "Mayorista");
        await CrearAsync("Lubricentro Sur", lista: "Publico");

        Assert.Contains(await BuscarAsync("texto=oeste"), c => c.Id == taller.Id);
        Assert.Contains(await BuscarAsync("texto=27-33333333-9"), c => c.Id == taller.Id);
        Assert.Equal(taller.Id, (await BuscarAsync($"texto={taller.Codigo}")).First().Id);
        Assert.DoesNotContain(await BuscarAsync("texto=oeste&lista=Publico"), c => c.Id == taller.Id);
    }

    [Fact]
    public async Task Editar_no_cambia_el_codigo_y_la_baja_lo_saca_del_listado()
    {
        var cliente = await CrearAsync("Cliente a editar");

        var cambioCodigo = await admin.PutAsJsonAsync($"/clientes/{cliente.Id}", Datos("Cliente a editar", codigo: "99999999"), Ct);
        var edicion = await admin.PutAsJsonAsync($"/clientes/{cliente.Id}", Datos("Cliente editado", descuento: 10, recargo: 3), Ct);
        await admin.PostAsync($"/clientes/{cliente.Id}/baja", null, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, cambioCodigo.StatusCode);
        var editado = (await edicion.Content.ReadFromJsonAsync<ClienteDto>(Ct))!;
        Assert.Equal(("Cliente editado", 10m, 3m), (editado.RazonSocial, editado.Descuento, editado.Recargo));
        Assert.DoesNotContain(await BuscarAsync("texto=editado"), c => c.Id == cliente.Id);
        Assert.Contains(await BuscarAsync("texto=editado&inactivos=true"), c => c.Id == cliente.Id);
    }

    [Fact]
    public async Task Consulta_ve_clientes_pero_no_los_modifica()
    {
        await admin.PostAsJsonAsync("/usuarios", new CrearUsuarioDto("grisc", "Gris", RolesPredefinidos.Consulta, "1234", null), Ct);
        var http = await api.ComoAsync("grisc", "1234");
        await http.PostAsJsonAsync("/auth/cambiar-clave", new { claveActual = "1234", claveNueva = "4321" }, Ct);
        http = await api.ComoAsync("grisc", "4321");

        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/clientes", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.PostAsJsonAsync("/clientes", Datos("x"), Ct)).StatusCode);
    }

    private static GuardarClienteDto Datos(
        string razonSocial, string? codigo = null, string condicion = "Monotributo", string? cuit = "20123456786",
        string lista = "Mayorista", decimal descuento = 0, decimal recargo = 0) =>
        new(codigo, razonSocial, null, cuit, condicion, "Calle Falsa 123", "Ciudad", "Provincia", "1000", null, null, lista,
            descuento, recargo, true, null, null);

    private async Task<ClienteDto> CrearAsync(
        string razonSocial, string? codigo = null, string? cuit = "20123456786", string lista = "Mayorista")
    {
        var respuesta = await admin.PostAsJsonAsync("/clientes", Datos(razonSocial, codigo, cuit: cuit, lista: lista), Ct);
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        return (await respuesta.Content.ReadFromJsonAsync<ClienteDto>(Ct))!;
    }

    private async Task<IReadOnlyList<ClienteResumenDto>> BuscarAsync(string query) =>
        (await admin.GetFromJsonAsync<PaginaDto<ClienteResumenDto>>($"/clientes?{query}", Ct))!.Items;
}
