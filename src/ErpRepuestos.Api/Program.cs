using ErpRepuestos.Api.Articulos;
using ErpRepuestos.Api.Clientes;
using ErpRepuestos.Api.Configuracion;
using ErpRepuestos.Api.Inventario;
using ErpRepuestos.Api.Seguridad;
using ErpRepuestos.Infrastructure;
using ErpRepuestos.Infrastructure.Auditoria;
using ErpRepuestos.Infrastructure.Persistencia;
using ErpRepuestos.Infrastructure.Seguridad;

var builder = WebApplication.CreateBuilder(args);

var cadenaConexion = builder.Configuration.GetConnectionString("Erp");
if (string.IsNullOrWhiteSpace(cadenaConexion))
{
    throw new InvalidOperationException("Falta la cadena de conexión 'ConnectionStrings:Erp'.");
}

var politicaClaves = builder.Configuration.GetSection(PoliticaClaves.Seccion).Get<PoliticaClaves>() ?? new PoliticaClaves();
builder.Services.AgregarInfraestructura(cadenaConexion, politicaClaves);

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
app.MapearUsuarios();
app.MapearRoles();
app.MapearAuditoria();
app.MapearArticulos();
app.MapearStock();
app.MapearClientes();
app.MapGet("/version", () => new { version = typeof(Program).Assembly.GetName().Version?.ToString() });

app.Run();

/// <summary>Visible para las pruebas de integración.</summary>
public partial class Program;
