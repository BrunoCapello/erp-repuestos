using ErpRepuestos.Contratos.Inventario;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Infrastructure.Comun;
using ErpRepuestos.Infrastructure.Inventario;

namespace ErpRepuestos.Api.Inventario;

public static class EndpointsStock
{
    public static void MapearStock(this IEndpointRouteBuilder app)
    {
        // Consultar stock: quien ve artículos. Ajustarlo: quien tiene el permiso de ajustes.
        var ver = app.MapGroup("/stock").RequireAuthorization(Permisos.ArticulosVer);

        ver.MapGet("/", (ServicioStock servicio, [AsParameters] FiltroStockDto filtro, CancellationToken ct) =>
            servicio.ConsultarAsync(filtro, ct));

        ver.MapGet("/articulo/{id:guid}", async (Guid id, ServicioStock servicio, CancellationToken ct) =>
            await servicio.DetalleAsync(id, ct) is { } d ? Results.Ok(d) : Results.NotFound());

        ver.MapGet("/articulo/{id:guid}/movimientos", (Guid id, int? cantidad, ServicioStock servicio, CancellationToken ct) =>
            servicio.MovimientosAsync(id, cantidad ?? 50, ct));

        app.MapPost("/stock/ajustes", async (NuevoAjusteStockDto datos, ServicioStock servicio, CancellationToken ct) =>
            (await servicio.AjustarAsync(datos, ct)) switch
            {
                { Correcto: true } r => Results.Ok(r.Valor),
                { Falla: TipoFalla.NoEncontrado } => Results.NotFound(),
                var r => Results.ValidationProblem(r.Errores.ToDictionary(), title: "Revisá los datos"),
            })
            .RequireAuthorization(Permisos.StockAjustar);
    }
}
