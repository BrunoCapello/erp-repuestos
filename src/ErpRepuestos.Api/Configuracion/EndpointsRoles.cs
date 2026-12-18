using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Infrastructure.Comun;
using ErpRepuestos.Infrastructure.Seguridad;

namespace ErpRepuestos.Api.Configuracion;

public static class EndpointsRoles
{
    public static void MapearRoles(this IEndpointRouteBuilder app)
    {
        var grupo = app.MapGroup("/roles").RequireAuthorization(Permisos.ConfiguracionRoles);

        grupo.MapGet("/", (ServicioRoles servicio, CancellationToken ct) => servicio.ListarAsync(ct));

        grupo.MapGet("/permisos", () => ServicioRoles.Catalogo());

        grupo.MapPost("/", async (GuardarRolDto datos, ServicioRoles servicio) =>
            Responder(await servicio.CrearAsync(datos), creado: true));

        grupo.MapPut("/{id:guid}", async (Guid id, GuardarRolDto datos, ServicioRoles servicio) =>
            Responder(await servicio.EditarAsync(id, datos)));

        grupo.MapDelete("/{id:guid}", async (Guid id, ServicioRoles servicio) =>
        {
            var resultado = await servicio.BorrarAsync(id);
            return resultado.Falla switch
            {
                null => Results.NoContent(),
                TipoFalla.NoEncontrado => Results.NotFound(),
                _ => Results.ValidationProblem(resultado.Errores.ToDictionary(), title: "No se puede borrar"),
            };
        });
    }

    private static IResult Responder(Resultado<RolDto> resultado, bool creado = false) => resultado.Falla switch
    {
        null when creado => TypedResults.Created($"/roles/{resultado.Valor!.Id}", resultado.Valor),
        null => TypedResults.Ok(resultado.Valor),
        TipoFalla.NoEncontrado => TypedResults.NotFound(),
        _ => TypedResults.ValidationProblem(resultado.Errores.ToDictionary(), title: "Revisá los datos"),
    };
}
