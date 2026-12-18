using ErpRepuestos.Infrastructure.Auditoria;
using ErpRepuestos.Infrastructure.Persistencia;
using ErpRepuestos.Infrastructure.Seguridad;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ErpRepuestos.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registra la base de datos, la auditoría e Identity (usuarios y roles).</summary>
    public static IServiceCollection AgregarInfraestructura(this IServiceCollection services, string cadenaConexion)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<AuditoriaInterceptor>();
        services.AddDbContext<ErpDbContext>((sp, opciones) => opciones
            .UseNpgsql(cadenaConexion)
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(sp.GetRequiredService<AuditoriaInterceptor>()));

        services.AddIdentityCore<Usuario>(opciones =>
            {
                opciones.Password.RequiredLength = 8;
                opciones.Password.RequireNonAlphanumeric = false;
                opciones.Lockout.MaxFailedAccessAttempts = 5;
                opciones.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                opciones.User.RequireUniqueEmail = false;
            })
            .AddRoles<Rol>()
            .AddEntityFrameworkStores<ErpDbContext>()
            .AddClaimsPrincipalFactory<FabricaPrincipalUsuario>()
            .AddErrorDescriber<MensajesIdentityEnCastellano>();

        services.AddScoped<ServicioIngreso>();

        services.AddScoped<InicializadorDatos>();
        return services;
    }
}
