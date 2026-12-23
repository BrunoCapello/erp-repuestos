using System.Security.Claims;
using ErpRepuestos.Api.Seguridad;
using ErpRepuestos.Api.Tesoreria;
using ErpRepuestos.Contratos.Compras;
using ErpRepuestos.Contratos.Tesoreria;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Compras;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Infrastructure.Compras;
using ErpRepuestos.Infrastructure.Tesoreria;
using ErpRepuestos.Infrastructure.Ventas;

namespace ErpRepuestos.Api.Compras;

public static class EndpointsCompras
{
    /// <summary>Una orden no compromete nada; las facturas y notas mueven deuda, stock y costos.</summary>
    private static string PermisoDe(string? tipo) => tipo == nameof(TipoCompra.OrdenCompra) ? Permisos.ComprasOrdenes : Permisos.ComprasComprobantes;

    public static void MapearCompras(this IEndpointRouteBuilder app)
    {
        var grupo = app.MapGroup("/compras").RequiereAlguno(Permisos.DeCompras);

        grupo.MapGet("/articulos", (string? texto, Guid? proveedorId, ConsultasCompras s, CancellationToken ct) => s.ArticulosAsync(texto, proveedorId, ct));
        grupo.MapGet("/articulos/proveedor", ([AsParameters] FiltroArticulosProveedorDto filtro, ConsultasCompras s, CancellationToken ct) => s.DelProveedorAsync(filtro, ct));
        grupo.MapGet("/articulos/{id:guid}/precios", async (Guid id, int? meses, ConsultasCompras s, CancellationToken ct) =>
            await s.PreciosAsync(id, meses ?? 3, ct) is { } precios ? Results.Ok(precios) : Results.NotFound());
        grupo.MapGet("/articulos/codigo/{codigo}", async (string codigo, Guid? proveedorId, ConsultasCompras s, CancellationToken ct) =>
            await s.ArticuloPorCodigoAsync(codigo, proveedorId, ct) is { } a ? Results.Ok(a) : Results.NotFound());
        grupo.MapGet("/faltantes", (Guid? proveedorId, bool? soloDelProveedor, ConsultasCompras s, CancellationToken ct) => s.FaltantesAsync(proveedorId, soloDelProveedor ?? false, ct));
        app.MapGet("/compras/libro-iva", ([AsParameters] FiltroLibroIvaDto filtro, ServicioLibroIva s, CancellationToken ct) => s.ComprasAsync(filtro, ct))
            .RequireAuthorization(Permisos.ComprasLibroIva);
        grupo.MapGet("/proxima-orden", async (ConsultasCompras s, CancellationToken ct) => Results.Ok(await s.ProximaOrdenAsync(ct)));
        grupo.MapGet("/proveedores/{id:guid}/saldo", async (Guid id, ConsultasCompras s, CancellationToken ct) =>
            await s.SaldoAsync(id, ct) is { } saldo ? Results.Ok(saldo) : Results.NotFound());

        grupo.MapGet("/comprobantes", ([AsParameters] FiltroComprasDto filtro, ConsultasCompras s, CancellationToken ct) => s.BuscarAsync(filtro, ct));
        grupo.MapGet("/comprobantes/{id:guid}", async (Guid id, ConsultasCompras s, CancellationToken ct) =>
            await s.ObtenerAsync(id, ct) is { } c ? Results.Ok(c) : Results.NotFound());
        grupo.MapPost("/comprobantes", async (NuevaCompraDto datos, ClaimsPrincipal u, ServicioCompras s, CancellationToken ct) =>
            u.Tiene(PermisoDe(datos.Tipo)) ? Respuestas.De(await s.GrabarAsync(datos, ct)) : Results.Forbid());
        grupo.MapPost("/comprobantes/{id:guid}/anular", async (Guid id, AnularDto? datos, ClaimsPrincipal u, ConsultasCompras c, ServicioCompras s, CancellationToken ct) =>
            await c.ObtenerAsync(id, ct) is not { } compra ? Results.NotFound()
            : u.Tiene(PermisoDe(compra.Tipo)) ? Respuestas.De(await s.AnularAsync(id, datos?.Motivo, ct)) : Results.Forbid());

        var cuentas = app.MapGroup("/compras").RequireAuthorization(Permisos.ComprasPagos);
        cuentas.MapGet("/cuentas/{id:guid}", async (Guid id, bool? todas, ServicioPagos s, CancellationToken ct) =>
            await s.ObtenerAsync(id, todas ?? false, ct) is { } c ? Results.Ok(c) : Results.NotFound());
        cuentas.MapGet("/cuentas/{id:guid}/movimientos", (Guid id, DateOnly? desde, DateOnly? hasta, ServicioPagos s, CancellationToken ct) => s.MovimientosAsync(id, desde, hasta, ct));
        cuentas.MapGet("/deudas", (string? texto, bool? vencidas, ServicioPagos s, CancellationToken ct) => s.DeudasAsync(texto, vencidas ?? false, ct));

        var pagos = cuentas.MapGroup("/pagos");
        pagos.MapGet("/", ([AsParameters] FiltroRecibosDto filtro, ServicioPagos s, CancellationToken ct) => s.PagosAsync(filtro, ct));
        pagos.MapGet("/{id:guid}", async (Guid id, ServicioPagos s, CancellationToken ct) => await s.ObtenerPagoAsync(id, ct) is { } p ? Results.Ok(p) : Results.NotFound());
        pagos.MapPost("/", async (NuevoReciboDto datos, ServicioPagos s, CancellationToken ct) => Respuestas.De(await s.PagarAsync(datos, ct)));
        pagos.MapPost("/{id:guid}/anular", async (Guid id, AnularDto? datos, ServicioPagos s, CancellationToken ct) => Respuestas.De(await s.AnularAsync(id, datos?.Motivo, ct)));

        // Con qué se puede pagar. Va acá porque el que paga no siempre tiene permiso sobre los bancos.
        pagos.MapGet("/cartera", (ServicioCheques s, CancellationToken ct) => s.ListarAsync(new FiltroChequesDto("EnCartera"), ct));
        pagos.MapGet("/chequeras", (ServicioBancos s, CancellationToken ct) => s.ChequerasAsync(false, ct));
    }
}
