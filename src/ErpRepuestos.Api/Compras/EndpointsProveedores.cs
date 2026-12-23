using ErpRepuestos.Api.Seguridad;
using ErpRepuestos.Api.Tesoreria;
using ErpRepuestos.Contratos.Compras;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Infrastructure.Compras;

namespace ErpRepuestos.Api.Compras;

public static class EndpointsProveedores
{
    public static void MapearProveedores(this IEndpointRouteBuilder app)
    {
        var grupo = app.MapGroup("/proveedores").RequiereAlguno(Permisos.DeCompras);
        var editar = app.MapGroup("/proveedores").RequireAuthorization(Permisos.ProveedoresEditar);

        grupo.MapGet("/", (ServicioProveedores s, [AsParameters] FiltroProveedoresDto filtro, CancellationToken ct) => s.BuscarAsync(filtro, ct));
        grupo.MapGet("/{id:guid}", async (Guid id, ServicioProveedores s, CancellationToken ct) =>
            await s.ObtenerAsync(id, ct) is { } p ? Results.Ok(p) : Results.NotFound());
        grupo.MapGet("/codigo/{codigo}", async (string codigo, ServicioProveedores s, CancellationToken ct) =>
            await s.ObtenerPorCodigoAsync(codigo, ct) is { } p ? Results.Ok(p) : Results.NotFound());
        editar.MapPost("/", async (GuardarProveedorDto datos, ServicioProveedores s) => Respuestas.De(await s.CrearAsync(datos)));
        editar.MapPut("/{id:guid}", async (Guid id, GuardarProveedorDto datos, ServicioProveedores s) => Respuestas.De(await s.EditarAsync(id, datos)));
        editar.MapPost("/{id:guid}/baja", async (Guid id, ServicioProveedores s) => Respuestas.De(await s.CambiarActivoAsync(id, activo: false)));
        editar.MapPost("/{id:guid}/reactivar", async (Guid id, ServicioProveedores s) => Respuestas.De(await s.CambiarActivoAsync(id, activo: true)));
    }
}
