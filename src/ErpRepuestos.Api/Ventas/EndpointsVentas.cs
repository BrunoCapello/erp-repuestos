using System.Security.Claims;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Domain.Ventas;
using ErpRepuestos.Infrastructure.Comun;
using ErpRepuestos.Infrastructure.Seguridad;
using ErpRepuestos.Infrastructure.Ventas;

namespace ErpRepuestos.Api.Ventas;

public static class EndpointsVentas
{
    public static void MapearVentas(this IEndpointRouteBuilder app)
    {
        // Para vender alcanza con poder hacer facturas o presupuestos.
        var vender = app.MapGroup("/ventas").RequireAuthorization();
        var comprobantes = app.MapGroup("/comprobantes").RequireAuthorization();

        vender.MapGet("/articulos", async (string? texto, Guid clienteId, Guid? depositoId, ListaPrecio? lista, ClaimsPrincipal usuario, ServicioVentas servicio, CancellationToken ct) =>
            PuedeVender(usuario) ? Responder(await servicio.BuscarArticulosAsync(texto, clienteId, depositoId, ct, lista)) : Results.Forbid());

        vender.MapGet("/articulos/codigo/{codigo}", async (string codigo, Guid clienteId, Guid? depositoId, ListaPrecio? lista, ClaimsPrincipal usuario, ServicioVentas servicio, CancellationToken ct) =>
            PuedeVender(usuario) ? Responder(await servicio.ArticuloPorCodigoAsync(codigo, clienteId, depositoId, ct, lista)) : Results.Forbid());
        vender.MapGet("/clientes/{id:guid}/saldo", async (Guid id, ClaimsPrincipal usuario, ServicioVentas servicio, CancellationToken ct) =>
            PuedeVender(usuario) ? Results.Ok(await servicio.SaldoCuentaCorrienteAsync(id, ct)) : Results.Forbid());
        vender.MapGet("/vendedores", async (ClaimsPrincipal usuario, ServicioUsuarios servicio, CancellationToken ct) =>
            PuedeVender(usuario) ? Results.Ok(await servicio.VendedoresAsync(ct)) : Results.Forbid());

        vender.MapGet("/consulta", async ([AsParameters] FiltroConsultaVentasDto filtro, ClaimsPrincipal usuario, ConsultasVentas servicio, CancellationToken ct) =>
            PuedeConsultar(usuario) ? Results.Ok(await servicio.ConsultarAsync(filtro, ct)) : Results.Forbid());
        vender.MapGet("/libro-iva", ([AsParameters] FiltroLibroIvaDto filtro, ServicioLibroIva servicio, CancellationToken ct) => servicio.VentasAsync(filtro, ct))
            .RequireAuthorization(Permisos.VentasConsultar);

        comprobantes.MapPost("/", async (NuevoComprobanteDto pedido, ClaimsPrincipal usuario, IModoActual modo, ServicioVentas servicio, CancellationToken ct) =>
        {
            // En negro la factura es un presupuesto: lleva su propio permiso.
            var permiso = pedido.Tipo switch
            {
                nameof(TipoComprobante.NotaPedido) => Permisos.PedidosCrear,
                nameof(TipoComprobante.Remito) => Permisos.RemitosCrear,
                nameof(TipoComprobante.Factura) when modo.Modo == ModoTrabajo.Negro => Permisos.PresupuestosCrear,
                _ => Permisos.FacturasCrear,
            };
            if (!usuario.HasClaim(ClaimsErp.Permiso, permiso))
            {
                return Results.Forbid();
            }

            var resultado = await servicio.ConfirmarAsync(pedido, ct);
            return resultado.Correcto ? Results.Created($"/comprobantes/{resultado.Valor!.Id}", resultado.Valor) : Responder(resultado);
        });

        comprobantes.MapGet("/pendientes", async (Guid clienteId, ClaimsPrincipal usuario, ServicioVentas servicio, CancellationToken ct) =>
            PuedeVender(usuario) ? Responder(await servicio.PendientesAsync(clienteId, ct)) : Results.Forbid());
        comprobantes.MapGet("/notas-pedido", async ([AsParameters] FiltroNotasPedidoDto filtro, ClaimsPrincipal usuario, ServicioVentas servicio, CancellationToken ct) =>
            usuario.HasClaim(ClaimsErp.Permiso, Permisos.PedidosCrear) ? Results.Ok(await servicio.NotasPedidoAsync(filtro, ct)) : Results.Forbid());
        comprobantes.MapPut("/{id:guid}/nota-pedido", async (Guid id, EditarNotaPedidoDto datos, ClaimsPrincipal usuario, ServicioVentas servicio, CancellationToken ct) =>
            usuario.HasClaim(ClaimsErp.Permiso, Permisos.PedidosCrear) ? Responder(await servicio.EditarNotaPedidoAsync(id, datos, ct)) : Results.Forbid());
        comprobantes.MapPost("/{id:guid}/anular", async (Guid id, AnularDto? datos, ClaimsPrincipal usuario, ServicioVentas servicio, CancellationToken ct) =>
            usuario.HasClaim(ClaimsErp.Permiso, Permisos.PedidosCrear) || usuario.HasClaim(ClaimsErp.Permiso, Permisos.RemitosCrear)
                ? Responder(await servicio.AnularAsync(id, datos?.Motivo, ct))
                : Results.Forbid());
        comprobantes.MapGet("/", async ([AsParameters] FiltroComprobantesDto filtro, ClaimsPrincipal usuario, ServicioVentas servicio, CancellationToken ct) =>
            PuedeConsultar(usuario) ? Results.Ok(await servicio.BuscarAsync(filtro, ct)) : Results.Forbid());

        comprobantes.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal usuario, ServicioVentas servicio, CancellationToken ct) =>
            !PuedeConsultar(usuario) ? Results.Forbid() : await servicio.ObtenerAsync(id, ct) is { } c ? Results.Ok(c) : Results.NotFound());

        var claves = app.MapGroup("/configuracion/claves-modo").RequireAuthorization(Permisos.ConfiguracionEmpresa);
        claves.MapGet("/", (ServicioModos servicio, CancellationToken ct) => servicio.EstadoAsync(ct));
        claves.MapPut("/", async (ClavesModoDto datos, ServicioModos servicio, CancellationToken ct) => Responder(await servicio.GuardarAsync(datos, ct)));
    }

    private static bool PuedeVender(ClaimsPrincipal u) =>
        u.HasClaim(ClaimsErp.Permiso, Permisos.FacturasCrear) || u.HasClaim(ClaimsErp.Permiso, Permisos.PresupuestosCrear)
        || u.HasClaim(ClaimsErp.Permiso, Permisos.PedidosCrear) || u.HasClaim(ClaimsErp.Permiso, Permisos.RemitosCrear);

    private static bool PuedeConsultar(ClaimsPrincipal u) => PuedeVender(u) || u.HasClaim(ClaimsErp.Permiso, Permisos.VentasConsultar);

    private static IResult Responder<T>(Resultado<T> resultado) => resultado.Falla switch
    {
        null => Results.Ok(resultado.Valor),
        TipoFalla.NoEncontrado => Results.NotFound(),
        _ => Results.ValidationProblem(resultado.Errores.ToDictionary(), title: "Revisá los datos"),
    };
}
