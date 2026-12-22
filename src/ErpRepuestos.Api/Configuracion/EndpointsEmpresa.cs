using System.Security.Claims;
using ErpRepuestos.Api.Tesoreria;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Infrastructure.Configuracion;
using ErpRepuestos.Infrastructure.Seguridad;

namespace ErpRepuestos.Api.Configuracion;

/// <summary>Datos de la empresa, y los datos para imprimir cada comprobante (lo imprime quien lo puede ver).</summary>
public static class EndpointsEmpresa
{
    private static readonly string[] DeVentas =
        [Permisos.FacturasCrear, Permisos.PresupuestosCrear, Permisos.PedidosCrear, Permisos.RemitosCrear, Permisos.VentasConsultar];

    public static void MapearEmpresa(this IEndpointRouteBuilder app)
    {
        var empresa = app.MapGroup("/configuracion/empresa").RequireAuthorization(Permisos.ConfiguracionEmpresa);
        empresa.MapGet("/", (ServicioEmpresa s, CancellationToken ct) => s.ObtenerAsync(ct));
        empresa.MapPut("/", async (EmpresaDto datos, ServicioEmpresa s, CancellationToken ct) => Respuestas.De(await s.GuardarAsync(datos, ct)));

        var imprimir = app.MapGroup("/impresion").RequireAuthorization();
        imprimir.MapGet("/venta/{id:guid}", async (Guid id, ClaimsPrincipal u, ServicioEmpresa s, CancellationToken ct) =>
            DeVentas.Any(p => u.HasClaim(ClaimsErp.Permiso, p)) ? O404(await s.VentaAsync(id, ct)) : Results.Forbid());
        imprimir.MapGet("/compra/{id:guid}", async (Guid id, ServicioEmpresa s, CancellationToken ct) => O404(await s.CompraAsync(id, ct)))
            .RequireAuthorization(Permisos.ComprasGestionar);
        imprimir.MapGet("/recibo/{id:guid}", async (Guid id, ServicioEmpresa s, CancellationToken ct) => O404(await s.ReciboAsync(id, ct)))
            .RequireAuthorization(Permisos.ClientesVer);
        imprimir.MapGet("/pago/{id:guid}", async (Guid id, ServicioEmpresa s, CancellationToken ct) => O404(await s.PagoAsync(id, ct)))
            .RequireAuthorization(Permisos.ComprasGestionar);
    }

    private static IResult O404(ParaImprimirDto? datos) => datos is null ? Results.NotFound() : Results.Ok(datos);
}
