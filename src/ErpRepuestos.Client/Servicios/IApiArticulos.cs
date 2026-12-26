using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Contratos.Configuracion;

namespace ErpRepuestos.Client.Servicios;

/// <summary>Artículos, sus clasificaciones (rubros, familias, marcas) y la cotización del dólar.</summary>
public interface IApiArticulos
{
    Task<ResultadoApi<PaginaDto<ArticuloResumenDto>>> BuscarArticulosAsync(FiltroArticulosDto filtro);

    /// <summary>Artículos activos por código propio, código de origen o descripción, para elegir uno.</summary>
    Task<ResultadoApi<BusquedaArticulosDto<ArticuloResumenDto>>> ElegirArticuloAsync(string texto);

    Task<ResultadoApi<ArticuloDto>> ObtenerArticuloAsync(Guid id);

    /// <summary>El artículo con ese código exacto ("09940" no es "9940"); null si no existe.</summary>
    Task<ResultadoApi<ArticuloDto?>> ObtenerArticuloPorCodigoAsync(string codigo);

    /// <summary>Ubicaciones que ya usa algún artículo.</summary>
    Task<ResultadoApi<IReadOnlyList<string>>> ListarUbicacionesAsync();

    /// <summary>Los proveedores activos, para la ficha y el filtro.</summary>
    Task<ResultadoApi<IReadOnlyList<OpcionProveedorDto>>> ProveedoresDeArticulosAsync();

    Task<ResultadoApi<ArticuloDto>> CrearArticuloAsync(GuardarArticuloDto datos);

    Task<ResultadoApi<ArticuloDto>> EditarArticuloAsync(Guid id, GuardarArticuloDto datos);

    Task<ResultadoApi<FotoArticuloDto>> FotoArticuloAsync(Guid id);

    /// <param name="foto">Null: saca la que tenía.</param>
    Task<ResultadoApi<ArticuloDto>> GuardarFotoArticuloAsync(Guid id, byte[]? foto);

    Task<ResultadoApi<ArticuloDto>> CambiarActivoArticuloAsync(Guid id, bool activo);

    Task<ResultadoApi<PaginaDto<ArticuloInactivoDto>>> ArticulosInactivosAsync(string? texto, int pagina);

    Task<ResultadoApi<CambioActivosDto>> CambiarActivosAsync(CambiarActivosDto datos);

    Task<ResultadoApi<CargaMarcasDto>> CargarMarcasAsync(CargarMarcasDto datos);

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
