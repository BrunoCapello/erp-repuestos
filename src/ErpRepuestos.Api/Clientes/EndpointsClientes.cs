using ErpRepuestos.Contratos.Clientes;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Infrastructure.Clientes;
using ErpRepuestos.Infrastructure.Comun;

namespace ErpRepuestos.Api.Clientes;

public static class EndpointsClientes
{
    public static void MapearClientes(this IEndpointRouteBuilder app)
    {
        var ver = app.MapGroup("/clientes").RequireAuthorization(Permisos.ClientesVer);
        var editar = app.MapGroup("/clientes").RequireAuthorization(Permisos.ClientesEditar);

        ver.MapGet("/", (ServicioClientes servicio, [AsParameters] FiltroClientesDto filtro, CancellationToken ct) =>
            servicio.BuscarAsync(filtro, ct));

        ver.MapGet("/lugares", (ServicioClientes servicio, CancellationToken ct) => servicio.LugaresAsync(ct));

        ver.MapGet("/{id:guid}", async (Guid id, ServicioClientes servicio, CancellationToken ct) =>
            await servicio.ObtenerAsync(id, ct) is { } c ? Results.Ok(c) : Results.NotFound());

        ver.MapGet("/codigo/{codigo}", async (string codigo, ServicioClientes servicio, CancellationToken ct) =>
            await servicio.ObtenerPorCodigoAsync(codigo, ct) is { } c ? Results.Ok(c) : Results.NotFound());

        editar.MapPost("/", async (GuardarClienteDto datos, ServicioClientes servicio) =>
            Responder(await servicio.CrearAsync(datos), c => $"/clientes/{c.Id}"));

        editar.MapPut("/{id:guid}", async (Guid id, GuardarClienteDto datos, ServicioClientes servicio) =>
            Responder(await servicio.EditarAsync(id, datos)));

        editar.MapPost("/{id:guid}/baja", async (Guid id, ServicioClientes servicio) =>
            Responder(await servicio.CambiarActivoAsync(id, activo: false)));

        editar.MapPost("/{id:guid}/reactivar", async (Guid id, ServicioClientes servicio) =>
            Responder(await servicio.CambiarActivoAsync(id, activo: true)));
    }

    private static IResult Responder<T>(Resultado<T> resultado, Func<T, string>? ubicacionSiCreado = null) => resultado.Falla switch
    {
        null when ubicacionSiCreado is not null => Results.Created(ubicacionSiCreado(resultado.Valor!), resultado.Valor),
        null => Results.Ok(resultado.Valor),
        TipoFalla.NoEncontrado => Results.NotFound(),
        _ => Results.ValidationProblem(resultado.Errores.ToDictionary(), title: "Revisá los datos"),
    };
}
