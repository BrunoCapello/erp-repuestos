using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Contratos.Configuracion;

namespace ErpRepuestos.Client.Servicios;

/// <summary>Artículos, sus clasificaciones (rubros, familias, marcas) y la cotización del dólar.</summary>
public interface IApiArticulos
{
    Task<ResultadoApi<PaginaDto<ArticuloResumenDto>>> BuscarArticulosAsync(
        string? texto, Guid? rubro, Guid? familia, Guid? marca, bool inactivos, int pagina, int tamano);

    Task<ResultadoApi<ArticuloDto>> ObtenerArticuloAsync(Guid id);

    Task<ResultadoApi<ArticuloDto>> CrearArticuloAsync(GuardarArticuloDto datos);

    Task<ResultadoApi<ArticuloDto>> EditarArticuloAsync(Guid id, GuardarArticuloDto datos);

    Task<ResultadoApi<ArticuloDto>> CambiarActivoArticuloAsync(Guid id, bool activo);

    /// <param name="tipo">"rubros", "familias" o "marcas".</param>
    Task<ResultadoApi<IReadOnlyList<ClasificacionDto>>> ListarClasificacionAsync(string tipo, bool inactivos);

    Task<ResultadoApi<ClasificacionDto>> CrearClasificacionAsync(string tipo, string nombre);

    Task<ResultadoApi<ClasificacionDto>> RenombrarClasificacionAsync(string tipo, Guid id, string nombre);

    Task<ResultadoApi<ClasificacionDto>> CambiarActivoClasificacionAsync(string tipo, Guid id, bool activo);

    /// <summary>Tramos de costo con el porcentaje de cada lista, ordenados por costo.</summary>
    Task<ResultadoApi<IReadOnlyList<TramoPrecioDto>>> ListarTramosAsync();

    /// <summary>Guarda la tabla completa; los tramos que no se mandan se dan de baja.</summary>
    Task<ResultadoApi<IReadOnlyList<TramoPrecioDto>>> GuardarTramosAsync(IReadOnlyList<TramoPrecioEditadoDto> tramos);

    /// <summary>Cuántos artículos cambiarían y una muestra, sin modificar nada.</summary>
    Task<ResultadoApi<VistaPreviaCostosDto>> VistaPreviaCostosAsync(ActualizacionCostosDto pedido);

    Task<ResultadoApi<ResultadoActualizacionCostosDto>> ActualizarCostosAsync(ActualizacionCostosDto pedido);

    /// <summary>La cotización vigente, o null si todavía no se cargó ninguna.</summary>
    Task<ResultadoApi<CotizacionDto?>> CotizacionVigenteAsync();

    Task<ResultadoApi<IReadOnlyList<CotizacionDto>>> HistorialCotizacionAsync();

    Task<ResultadoApi<CotizacionDto>> RegistrarCotizacionAsync(decimal valor);
}
