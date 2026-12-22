using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Domain.Configuracion;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Infrastructure.Comun;
using ErpRepuestos.Infrastructure.Configuracion;

namespace ErpRepuestos.Api.Configuracion;

/// <summary>Tablas auxiliares. Las lee cualquiera (se eligen en los comprobantes); las cambia quien configura la empresa.</summary>
public static class EndpointsTablas
{
    public static void MapearTablas(this IEndpointRouteBuilder app)
    {
        var tablas = app.MapGroup("/tablas/{tipo}").RequireAuthorization();
        tablas.MapGet("/", (TipoTabla tipo, bool? inactivos, ServicioTablas servicio, CancellationToken ct) =>
            servicio.ListarAsync(tipo, inactivos == true, ct));
        tablas.MapPost("/", async (TipoTabla tipo, GuardarItemTablaDto datos, ServicioTablas servicio, CancellationToken ct) =>
            Responder(await servicio.CrearAsync(tipo, datos, ct))).RequireAuthorization(Permisos.ConfiguracionEmpresa);
        tablas.MapPut("/{id:guid}", async (TipoTabla tipo, Guid id, GuardarItemTablaDto datos, ServicioTablas servicio, CancellationToken ct) =>
            Responder(await servicio.EditarAsync(tipo, id, datos, ct))).RequireAuthorization(Permisos.ConfiguracionEmpresa);
        tablas.MapPost("/{id:guid}/baja", async (TipoTabla tipo, Guid id, ServicioTablas servicio, CancellationToken ct) =>
            Responder(await servicio.CambiarActivoAsync(tipo, id, false, ct))).RequireAuthorization(Permisos.ConfiguracionEmpresa);
        tablas.MapPost("/{id:guid}/reactivar", async (TipoTabla tipo, Guid id, ServicioTablas servicio, CancellationToken ct) =>
            Responder(await servicio.CambiarActivoAsync(tipo, id, true, ct))).RequireAuthorization(Permisos.ConfiguracionEmpresa);
    }

    private static IResult Responder<T>(Resultado<T> resultado) => resultado.Falla switch
    {
        null => Results.Ok(resultado.Valor),
        TipoFalla.NoEncontrado => Results.NotFound(),
        _ => Results.ValidationProblem(resultado.Errores.ToDictionary(), title: "Revisá los datos"),
    };
}
