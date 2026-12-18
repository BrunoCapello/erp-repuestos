using System.Net;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ErpRepuestos.Tests;

public sealed class ApiPruebas(BaseDeDatosDePrueba bd) : IClassFixture<BaseDeDatosDePrueba>, IAsyncLifetime
{
    private WebApplicationFactory<Program> fabrica = null!;

    public ValueTask InitializeAsync()
    {
        fabrica = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
            b.UseSetting("ConnectionStrings:Erp", bd.CadenaConexion)
             .UseSetting("Erp:ClaveAdministradorInicial", "Admin1234"));
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync() => await fabrica.DisposeAsync();

    [Fact]
    public async Task Salud_responde_ok_con_la_base_conectada()
    {
        var respuesta = await fabrica.CreateClient().GetAsync("/salud", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
    }

    [Fact]
    public async Task Al_arrancar_crea_roles_predefinidos_y_deposito_central()
    {
        _ = fabrica.CreateClient();
        using var scope = fabrica.Services.CreateScope();
        var contexto = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var ct = TestContext.Current.CancellationToken;

        var roles = await contexto.Roles.Select(r => r.Name).ToListAsync(ct);
        Assert.Equivalent(RolesPredefinidos.PermisosIniciales.Keys, roles);
        Assert.Single(await contexto.Depositos.ToListAsync(ct));
    }
}
