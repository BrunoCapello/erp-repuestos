using System.Security.Claims;
using ErpRepuestos.Api.Seguridad;
using ErpRepuestos.Api.Tesoreria;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Domain.Ventas;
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

        var depositos = app.MapGroup("/configuracion/depositos").RequireAuthorization(Permisos.ConfiguracionEmpresa);
        depositos.MapGet("/", (ServicioDepositos s, CancellationToken ct) => s.ListarAsync(ct));
        depositos.MapPost("/", async (GuardarDepositoDto datos, ServicioDepositos s, CancellationToken ct) => Respuestas.De(await s.GuardarAsync(null, datos, ct)));
        depositos.MapPut("/{id:guid}", async (Guid id, GuardarDepositoDto datos, ServicioDepositos s, CancellationToken ct) => Respuestas.De(await s.GuardarAsync(id, datos, ct)));
        depositos.MapPut("/{id:guid}/activo", async (Guid id, bool valor, ServicioDepositos s, CancellationToken ct) => Respuestas.De(await s.CambiarActivoAsync(id, valor, ct)));

        var puntos = app.MapGroup("/configuracion/puntos-venta").RequireAuthorization(Permisos.ConfiguracionEmpresa);
        puntos.MapGet("/", (ServicioPuntosVenta s, CancellationToken ct) => s.ListarAsync(ct));
        puntos.MapGet("/{circuito}", (Circuito circuito, int? numero, ServicioPuntosVenta s, CancellationToken ct) => s.ObtenerAsync(circuito, numero, ct));
        puntos.MapPut("/{circuito}", async (Circuito circuito, GuardarPuntoVentaDto datos, ServicioPuntosVenta s, CancellationToken ct) =>
            Respuestas.De(await s.GuardarAsync(circuito, datos, ct)));

        app.MapGet("/inicio", (ClaimsPrincipal u, ServicioInicio s, CancellationToken ct) => s.AvisosAsync(p => u.HasClaim(ClaimsErp.Permiso, p), ct)).RequireAuthorization();

        var etiquetas = app.MapGroup("/etiquetas").RequireAuthorization(Permisos.ArticulosEtiquetas);
        etiquetas.MapGet("/", (ServicioEtiquetas s, CancellationToken ct) => s.ObtenerAsync(ct));
        etiquetas.MapPut("/formato", async (FormatoEtiquetasDto datos, ServicioEtiquetas s, CancellationToken ct) => Respuestas.De(await s.GuardarAsync(datos, ct)));

        var imprimir = app.MapGroup("/impresion").RequireAuthorization();
        imprimir.MapGet("/venta/{id:guid}", async (Guid id, ClaimsPrincipal u, ServicioEmpresa s, CancellationToken ct) =>
            DeVentas.Any(p => u.HasClaim(ClaimsErp.Permiso, p)) ? O404(await s.VentaAsync(id, ct)) : Results.Forbid());
        imprimir.MapGet("/compra/{id:guid}", async (Guid id, ServicioEmpresa s, CancellationToken ct) => O404(await s.CompraAsync(id, ct)))
            .RequiereAlguno(Permisos.ComprasOrdenes, Permisos.ComprasComprobantes, Permisos.ComprasPagos);
        imprimir.MapGet("/recibo/{id:guid}", async (Guid id, ServicioEmpresa s, CancellationToken ct) => O404(await s.ReciboAsync(id, ct)))
            .RequireAuthorization(Permisos.ClientesVer);
        imprimir.MapGet("/pago/{id:guid}", async (Guid id, ServicioEmpresa s, CancellationToken ct) => O404(await s.PagoAsync(id, ct)))
            .RequireAuthorization(Permisos.ComprasPagos);
    }

    private static IResult O404(ParaImprimirDto? datos) => datos is null ? Results.NotFound() : Results.Ok(datos);
}
