using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Infrastructure.Comun;
using ErpRepuestos.Infrastructure.Seguridad;

namespace ErpRepuestos.Api.Configuracion;

public static class EndpointsUsuarios
{
    public static void MapearUsuarios(this IEndpointRouteBuilder app)
    {
        var grupo = app.MapGroup("/usuarios").RequireAuthorization(Permisos.ConfiguracionUsuarios);

        grupo.MapGet("/", (ServicioUsuarios servicio, CancellationToken ct) => servicio.ListarAsync(ct));

        grupo.MapGet("/roles", (ServicioUsuarios servicio, CancellationToken ct) => servicio.NombresDeRolesAsync(ct));

        grupo.MapPost("/", async (CrearUsuarioDto datos, ServicioUsuarios servicio) =>
            Responder(await servicio.CrearAsync(datos), creado: true));

        grupo.MapPut("/{id:guid}", async (Guid id, EditarUsuarioDto datos, ServicioUsuarios servicio) =>
            Responder(await servicio.EditarAsync(id, datos)));

        grupo.MapPost("/{id:guid}/baja", async (Guid id, ServicioUsuarios servicio) =>
            Responder(await servicio.DarDeBajaAsync(id)));

        grupo.MapPost("/{id:guid}/reactivar", async (Guid id, ServicioUsuarios servicio) =>
            Responder(await servicio.ReactivarAsync(id)));

        grupo.MapPost("/{id:guid}/resetear-clave", async (Guid id, ResetearClaveDto datos, ServicioUsuarios servicio) =>
            Responder(await servicio.ResetearClaveAsync(id, datos.ClaveNueva)));

        grupo.MapPost("/{id:guid}/desbloquear", async (Guid id, ServicioUsuarios servicio) =>
            Responder(await servicio.DesbloquearAsync(id)));
    }

    private static IResult Responder(Resultado<UsuarioDto> resultado, bool creado = false) => resultado.Falla switch
    {
        null when creado => TypedResults.Created($"/usuarios/{resultado.Valor!.Id}", resultado.Valor),
        null => TypedResults.Ok(resultado.Valor),
        TipoFalla.NoEncontrado => TypedResults.NotFound(),
        _ => TypedResults.ValidationProblem(resultado.Errores.ToDictionary(), title: "Revisá los datos"),
    };
}
