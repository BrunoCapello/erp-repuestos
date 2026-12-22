using System.Security.Claims;
using ErpRepuestos.Contratos.Tesoreria;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Infrastructure.Seguridad;
using ErpRepuestos.Infrastructure.Tesoreria;

namespace ErpRepuestos.Api.Tesoreria;

/// <summary>Cuenta corriente de clientes y cobranza. Verla pide "clientes.ver"; cobrar, "facturas.crear" (o presupuestos, en negro).</summary>
public static class EndpointsCuentaCorriente
{
    public static void MapearCuentaCorriente(this IEndpointRouteBuilder app)
    {
        var ver = app.MapGroup("/cuenta-corriente").RequireAuthorization(Permisos.ClientesVer);
        ver.MapGet("/clientes/{id:guid}", async (Guid id, bool? remitos, bool? todas, ServicioCuentaCorriente servicio, CancellationToken ct) =>
            await servicio.ObtenerAsync(id, remitos ?? false, todas ?? false, ct) is { } cuenta ? Results.Ok(cuenta) : Results.NotFound());
        ver.MapGet("/clientes/{id:guid}/movimientos", (Guid id, DateOnly? desde, DateOnly? hasta, ServicioCuentaCorriente servicio, CancellationToken ct) =>
            servicio.MovimientosAsync(id, desde, hasta, ct));
        ver.MapGet("/deudas", (string? texto, string? vendedor, bool? vencidas, ServicioCuentaCorriente servicio, CancellationToken ct) =>
            servicio.DeudasAsync(texto, vendedor, vencidas ?? false, ct));

        var recibos = app.MapGroup("/recibos").RequireAuthorization(Permisos.ClientesVer);
        recibos.MapGet("/", ([AsParameters] FiltroRecibosDto filtro, ServicioCuentaCorriente servicio, CancellationToken ct) => servicio.RecibosAsync(filtro, ct));
        recibos.MapGet("/{id:guid}", async (Guid id, ServicioCuentaCorriente servicio, CancellationToken ct) =>
            await servicio.ObtenerReciboAsync(id, ct) is { } recibo ? Results.Ok(recibo) : Results.NotFound());
        recibos.MapPost("/", async (NuevoReciboDto pedido, ClaimsPrincipal usuario, ServicioCuentaCorriente servicio, CancellationToken ct) =>
            PuedeCobrar(usuario) ? Respuestas.De(await servicio.CobrarAsync(pedido, ct)) : Results.Forbid());
        recibos.MapPost("/{id:guid}/anular", async (Guid id, AnularDto datos, ClaimsPrincipal usuario, ServicioCuentaCorriente servicio, CancellationToken ct) =>
            PuedeCobrar(usuario) ? Respuestas.De(await servicio.AnularReciboAsync(id, datos.Motivo, ct)) : Results.Forbid());
    }

    private static bool PuedeCobrar(ClaimsPrincipal u) =>
        u.HasClaim(ClaimsErp.Permiso, Permisos.FacturasCrear) || u.HasClaim(ClaimsErp.Permiso, Permisos.PresupuestosCrear);
}
