using ErpRepuestos.Domain.Auditoria;
using ErpRepuestos.Domain.Inventario;
using ErpRepuestos.Infrastructure;
using ErpRepuestos.Infrastructure.Auditoria;
using ErpRepuestos.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ErpRepuestos.Tests;

public sealed class AuditoriaPruebas(BaseDeDatosDePrueba bd) : IClassFixture<BaseDeDatosDePrueba>, IAsyncLifetime
{
    private ServiceProvider servicios = null!;

    public async ValueTask InitializeAsync()
    {
        servicios = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IUsuarioActual>(new UsuarioDePrueba())
            .AgregarInfraestructura(bd.CadenaConexion)
            .BuildServiceProvider();
        using var scope = servicios.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ErpDbContext>().Database.MigrateAsync();
    }

    public async ValueTask DisposeAsync() => await servicios.DisposeAsync();

    [Fact]
    public async Task Alta_modificacion_y_baja_quedan_registradas_con_usuario()
    {
        var ct = TestContext.Current.CancellationToken;
        var deposito = new Deposito { Nombre = "Depósito 2" };

        using (var scope = servicios.CreateScope())
        {
            var contexto = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
            contexto.Depositos.Add(deposito);
            await contexto.SaveChangesAsync(ct);

            deposito.Direccion = "Calle 123";
            await contexto.SaveChangesAsync(ct);

            deposito.DarDeBaja();
            await contexto.SaveChangesAsync(ct);
        }

        using (var scope = servicios.CreateScope())
        {
            var contexto = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
            var registros = await contexto.Auditoria
                .Where(r => r.EntidadId == deposito.Id.ToString())
                .OrderBy(r => r.Id)
                .ToListAsync(ct);

            Assert.Equal(
                [AccionAuditoria.Alta, AccionAuditoria.Modificacion, AccionAuditoria.Baja],
                registros.Select(r => r.Accion));
            Assert.All(registros, r => Assert.Equal("ana", r.Usuario));
            Assert.Contains("Calle 123", registros[1].Cambios);

            var guardado = await contexto.Depositos.SingleAsync(d => d.Id == deposito.Id, ct);
            Assert.False(guardado.Activo);
            Assert.NotNull(guardado.ModificadoEn);
        }
    }

    [Fact]
    public async Task Borrar_fisicamente_no_esta_permitido()
    {
        var ct = TestContext.Current.CancellationToken;
        using var scope = servicios.CreateScope();
        var contexto = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        var deposito = new Deposito { Nombre = "Para borrar" };
        contexto.Depositos.Add(deposito);
        await contexto.SaveChangesAsync(ct);

        contexto.Depositos.Remove(deposito);

        await Assert.ThrowsAsync<InvalidOperationException>(() => contexto.SaveChangesAsync(ct));
    }

    private sealed class UsuarioDePrueba : IUsuarioActual
    {
        public string Nombre => "ana";
    }
}
