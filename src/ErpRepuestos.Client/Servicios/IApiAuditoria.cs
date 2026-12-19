using ErpRepuestos.Contratos.Configuracion;

namespace ErpRepuestos.Client.Servicios;

/// <summary>Consulta de la auditoría (requiere el permiso configuracion.auditoria).</summary>
public interface IApiAuditoria
{
    Task<ResultadoApi<FiltrosAuditoriaDto>> FiltrosAuditoriaAsync();

    Task<ResultadoApi<PaginaDto<RegistroAuditoriaDto>>> ConsultarAuditoriaAsync(
        DateTimeOffset? desde, DateTimeOffset? hasta, string? usuario, string? accion, string? entidad, int pagina, int tamano);
}
