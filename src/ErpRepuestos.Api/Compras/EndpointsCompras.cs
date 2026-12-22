using ErpRepuestos.Api.Tesoreria;
using ErpRepuestos.Contratos.Compras;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Infrastructure.Compras;

namespace ErpRepuestos.Api.Compras;

public static class EndpointsCompras
{
    public static void MapearCompras(this IEndpointRouteBuilder app)
    {
        var grupo = app.MapGroup("/compras").RequireAuthorization(Permisos.ComprasGestionar);

        grupo.MapGet("/articulos", (string? texto, Guid? proveedorId, ConsultasCompras s, CancellationToken ct) => s.ArticulosAsync(texto, proveedorId, ct));
        grupo.MapGet("/articulos/codigo/{codigo}", async (string codigo, Guid? proveedorId, ConsultasCompras s, CancellationToken ct) =>
            await s.ArticuloPorCodigoAsync(codigo, proveedorId, ct) is { } a ? Results.Ok(a) : Results.NotFound());
        grupo.MapGet("/faltantes", (Guid? proveedorId, bool? soloDelProveedor, ConsultasCompras s, CancellationToken ct) => s.FaltantesAsync(proveedorId, soloDelProveedor ?? false, ct));
        grupo.MapGet("/proxima-orden", async (ConsultasCompras s, CancellationToken ct) => Results.Ok(await s.ProximaOrdenAsync(ct)));
        grupo.MapGet("/proveedores/{id:guid}/saldo", async (Guid id, ConsultasCompras s, CancellationToken ct) =>
            await s.SaldoAsync(id, ct) is { } saldo ? Results.Ok(saldo) : Results.NotFound());

        grupo.MapGet("/comprobantes", (string? tipo, DateOnly? desde, DateOnly? hasta, string? texto, Guid? proveedorId, bool? pendientes, bool? anulados, ConsultasCompras s, CancellationToken ct) =>
            s.BuscarAsync(new FiltroComprasDto(tipo, desde, hasta, texto, proveedorId, pendientes ?? false, anulados ?? false), ct));
        grupo.MapGet("/comprobantes/{id:guid}", async (Guid id, ConsultasCompras s, CancellationToken ct) =>
            await s.ObtenerAsync(id, ct) is { } c ? Results.Ok(c) : Results.NotFound());
        grupo.MapPost("/comprobantes", async (NuevaCompraDto datos, ServicioCompras s, CancellationToken ct) => Respuestas.De(await s.GrabarAsync(datos, ct)));
        grupo.MapPost("/comprobantes/{id:guid}/anular", async (Guid id, AnularDto? datos, ServicioCompras s, CancellationToken ct) =>
            Respuestas.De(await s.AnularAsync(id, datos?.Motivo, ct)));
    }
}
