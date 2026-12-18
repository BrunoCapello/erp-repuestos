using ErpRepuestos.Api.Inventario;
using ErpRepuestos.Api.Seguridad;
using ErpRepuestos.Infrastructure;
using ErpRepuestos.Infrastructure.Auditoria;
using ErpRepuestos.Infrastructure.Persistencia;

var builder = WebApplication.CreateBuilder(args);

var cadenaConexion = builder.Configuration.GetConnectionString("Erp");
if (string.IsNullOrWhiteSpace(cadenaConexion))
{
    throw new InvalidOperationException("Falta la cadena de conexión 'ConnectionStrings:Erp'.");
}

builder.Services.AgregarInfraestructura(cadenaConexion);

builder.Services.AgregarSeguridad();
builder.Services.AddScoped<IUsuarioActual, UsuarioActualHttp>();

builder.Services.AddHealthChecks().AddDbContextCheck<ErpDbContext>("base-de-datos");

var app = builder.Build();

if (app.Configuration.GetValue("Erp:InicializarAlArrancar", true))
{
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<InicializadorDatos>()
        .EjecutarAsync(app.Configuration["Erp:ClaveAdministradorInicial"]);
}

app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/salud");
app.MapearAuth();
app.MapearDepositos();
app.MapGet("/version", () => new { version = typeof(Program).Assembly.GetName().Version?.ToString() });

app.Run();

/// <summary>Visible para las pruebas de integración.</summary>
public partial class Program;
