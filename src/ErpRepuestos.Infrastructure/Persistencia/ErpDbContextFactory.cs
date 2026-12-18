using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ErpRepuestos.Infrastructure.Persistencia;

/// <summary>Solo para las herramientas de EF (dotnet ef migrations add ...). No se usa en ejecución.</summary>
public sealed class ErpDbContextFactory : IDesignTimeDbContextFactory<ErpDbContext>
{
    public ErpDbContext CreateDbContext(string[] args)
    {
        var opciones = new DbContextOptionsBuilder<ErpDbContext>()
            .UseNpgsql("Host=localhost;Database=erp_disenio;Username=postgres")
            .UseSnakeCaseNamingConvention()
            .Options;
        return new ErpDbContext(opciones);
    }
}
