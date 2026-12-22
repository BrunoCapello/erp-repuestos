using ErpRepuestos.Contratos.Clientes;
using ErpRepuestos.Contratos.Configuracion;

namespace ErpRepuestos.Client.Servicios;

/// <summary>Maestro de clientes.</summary>
public interface IApiClientes
{
    Task<ResultadoApi<PaginaDto<ClienteResumenDto>>> BuscarClientesAsync(FiltroClientesDto filtro);

    Task<ResultadoApi<LugaresClientesDto>> LugaresClientesAsync();

    Task<ResultadoApi<ClienteDto>> ObtenerClienteAsync(Guid id);

    Task<ResultadoApi<ClienteDto>> CrearClienteAsync(GuardarClienteDto datos);

    Task<ResultadoApi<ClienteDto>> EditarClienteAsync(Guid id, GuardarClienteDto datos);

    Task<ResultadoApi<ClienteDto>> CambiarActivoClienteAsync(Guid id, bool activo);
}
