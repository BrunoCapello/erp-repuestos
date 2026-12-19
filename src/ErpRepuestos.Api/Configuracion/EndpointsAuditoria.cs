using ErpRepuestos.Domain.Auditoria;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Infrastructure.Auditoria;

namespace ErpRepuestos.Api.Configuracion;

public static class EndpointsAuditoria
{
    public static void MapearAuditoria(this IEndpointRouteBuilder app)
    {
        var grupo = app.MapGroup("/auditoria").RequireAuthorization(Permisos.ConfiguracionAuditoria);

        // Solo lectura: la auditoría no tiene alta, edición ni borrado por API.
        grupo.MapGet("/", (
            ServicioConsultaAuditoria servicio,
            DateTimeOffset? desde,
            DateTimeOffset? hasta,
            string? usuario,
            AccionAuditoria? accion,
            string? entidad,
            int? pagina,
            int? tamano,
            CancellationToken ct) =>
            servicio.ConsultarAsync(desde, hasta, usuario, accion, entidad, pagina ?? 1, tamano ?? 50, ct));

        grupo.MapGet("/filtros", (ServicioConsultaAuditoria servicio, CancellationToken ct) => servicio.FiltrosAsync(ct));
    }
}
