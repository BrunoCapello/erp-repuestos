using System.Net;
using System.Net.Http.Json;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Infrastructure.Seguridad;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ErpRepuestos.Tests;

public sealed class PoliticaClavesPruebas(BaseDeDatosDePrueba bd) : IClassFixture<BaseDeDatosDePrueba>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Por_defecto_alcanza_con_un_pin_de_4_numeros()
    {
        await using var api = new ApiDePrueba(bd.CadenaConexion);
        var admin = await api.ComoAdminAsync();

        var creado = await admin.PostAsJsonAsync("/usuarios", new CrearUsuarioDto("mostrador", "Mostrador", RolesPredefinidos.Vendedor, "1045", null), Ct);

        Assert.Equal(HttpStatusCode.Created, creado.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await api.Fabrica.CreateClient()
            .PostAsJsonAsync("/auth/ingresar", new { usuario = "mostrador", clave = "1045" }, Ct)).StatusCode);
    }

    [Fact]
    public void La_descripcion_refleja_la_configuracion()
    {
        Assert.Equal("Mínimo 4 caracteres.", new PoliticaClaves().Descripcion());
        Assert.Equal(
            "Mínimo 8 caracteres, con al menos una mayúscula y un número.",
            new PoliticaClaves { LargoMinimo = 8, RequiereMayuscula = true, RequiereNumero = true }.Descripcion());
    }

    [Fact]
    public async Task Una_politica_mas_estricta_se_configura_en_appsettings()
    {
        await using var fabrica = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b
            .UseSetting("ConnectionStrings:Erp", bd.CadenaConexion)
            .UseSetting("Erp:ClaveAdministradorInicial", ApiDePrueba.ClaveInicialAdmin)
            .UseSetting("Erp:Claves:LargoMinimo", "8")
            .UseSetting("Erp:Claves:RequiereNumero", "true"));
        var http = fabrica.CreateClient();

        var reglas = await http.GetFromJsonAsync<Reglas>("/auth/reglas-clave", Ct);

        Assert.Equal("Mínimo 8 caracteres, con al menos un número.", reglas!.Descripcion);
    }

    private sealed record Reglas(string Descripcion);
}
