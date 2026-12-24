using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Infrastructure.Articulos;
using ErpRepuestos.Infrastructure.Auditoria;
using ErpRepuestos.Infrastructure.Arca;
using ErpRepuestos.Infrastructure.Backups;
using ErpRepuestos.Infrastructure.Clientes;
using ErpRepuestos.Infrastructure.Compras;
using ErpRepuestos.Infrastructure.Configuracion;
using ErpRepuestos.Infrastructure.Inventario;
using ErpRepuestos.Infrastructure.Migracion;
using ErpRepuestos.Infrastructure.Persistencia;
using ErpRepuestos.Infrastructure.Seguridad;
using ErpRepuestos.Infrastructure.Tesoreria;
using ErpRepuestos.Infrastructure.Ventas;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ErpRepuestos.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Registra la base de datos, la auditoría e Identity (usuarios y roles).</summary>
    public static IServiceCollection AgregarInfraestructura(
        this IServiceCollection services, string cadenaConexion, PoliticaClaves? politicaClaves = null, OpcionesVentas? opcionesVentas = null,
        OpcionesArca? opcionesArca = null)
    {
        services.AddSingleton(opcionesVentas ?? new OpcionesVentas());
        services.AddSingleton(opcionesArca ?? new OpcionesArca());
        services.AddSingleton<AlmacenArca>();
        services.AddSingleton<ITransporteArca, TransporteArcaHttp>();
        services.AddSingleton<ClienteArca>();
        services.AddSingleton<EstadoConexionArca>();
        services.AddScoped<ServicioArca>();
        services.AddScoped<IModoActual>(_ => new ModoFijo());
        var politica = politicaClaves ?? new PoliticaClaves();
        services.AddSingleton(politica);

        services.AddSingleton(TimeProvider.System);
        services.AddScoped<AuditoriaInterceptor>();
        services.AddDbContext<ErpDbContext>((sp, opciones) => opciones
            .UseNpgsql(cadenaConexion)
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(sp.GetRequiredService<AuditoriaInterceptor>()));

        services.AddIdentityCore<Usuario>(opciones =>
            {
                opciones.Password.RequiredLength = politica.LargoMinimo;
                opciones.Password.RequiredUniqueChars = 1;
                opciones.Password.RequireDigit = politica.RequiereNumero;
                opciones.Password.RequireUppercase = politica.RequiereMayuscula;
                opciones.Password.RequireLowercase = politica.RequiereMinuscula;
                opciones.Password.RequireNonAlphanumeric = politica.RequiereSimbolo;
                opciones.Lockout.MaxFailedAccessAttempts = politica.IntentosAntesDeBloquear;
                opciones.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(politica.MinutosDeBloqueo);
                opciones.User.RequireUniqueEmail = false;
            })
            .AddRoles<Rol>()
            .AddEntityFrameworkStores<ErpDbContext>()
            .AddClaimsPrincipalFactory<FabricaPrincipalUsuario>()
            .AddErrorDescriber<MensajesIdentityEnCastellano>();

        services.AddScoped<ServicioIngreso>();
        services.AddScoped<ServicioUsuarios>();
        services.AddScoped<ServicioRoles>();
        services.AddScoped<ServicioConsultaAuditoria>();
        services.AddScoped<ServicioCotizacion>();
        services.AddScoped<ServicioArticulos>();
        services.AddScoped<ServicioActualizacionCostos>();
        services.AddScoped<ServicioTablaPrecios>();
        services.AddScoped<ServicioStock>();
        services.AddScoped<ServicioMigracion>();
        services.AddScoped<ServicioMigracionFotos>();
        services.AddScoped<ServicioMigracionBancos>();
        services.AddScoped<ServicioMigracionSaldos>();
        services.AddScoped<ServicioClientes>();
        services.AddScoped<ServicioProveedores>();
        services.AddScoped<ServicioCompras>();
        services.AddScoped<ConsultasCompras>();
        services.AddScoped<ServicioPagos>();
        services.AddScoped<ServicioVentas>();
        services.AddScoped<ServicioModos>();
        services.AddScoped<ConsultasVentas>();
        services.AddScoped<ServicioLibroIva>();
        services.AddScoped<ServicioCuentaCorriente>();
        services.AddScoped<ServicioCheques>();
        services.AddScoped<ServicioBancos>();
        services.AddScoped<ServicioSucursales>();
        services.AddScoped<ServicioMovimientosFondos>();
        services.AddScoped<ServicioTablas>();
        services.AddScoped<ServicioDepositos>();
        services.AddScoped<ServicioPuntosVenta>();
        services.AddScoped<ServicioEtiquetas>();
        services.AddScoped<ServicioInicio>();
        services.AddScoped<ServicioEmpresa>();
        services.AddScoped<ServicioBackups>();
        services.AddScoped<ServicioClasificaciones<Rubro>>();
        services.AddScoped<ServicioClasificaciones<Familia>>();
        services.AddScoped<ServicioClasificaciones<Marca>>();

        services.AddScoped<InicializadorDatos>();
        return services;
    }
}
