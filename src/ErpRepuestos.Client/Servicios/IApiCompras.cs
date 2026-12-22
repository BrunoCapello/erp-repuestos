using ErpRepuestos.Contratos.Compras;
using ErpRepuestos.Contratos.Configuracion;

namespace ErpRepuestos.Client.Servicios;

/// <summary>Proveedores y comprobantes de compra.</summary>
public interface IApiCompras
{
    Task<ResultadoApi<PaginaDto<ProveedorResumenDto>>> ProveedoresAsync(FiltroProveedoresDto filtro);

    Task<ResultadoApi<ProveedorDto>> ProveedorAsync(Guid id);

    /// <summary>null si no hay ninguno con ese código.</summary>
    Task<ResultadoApi<ProveedorDto?>> ProveedorPorCodigoAsync(string codigo);

    /// <param name="id">null: uno nuevo.</param>
    Task<ResultadoApi<ProveedorDto>> GuardarProveedorAsync(Guid? id, GuardarProveedorDto datos);

    Task<ResultadoApi<ProveedorDto>> CambiarActivoProveedorAsync(Guid id, bool activo);

    /// <summary>Tablas auxiliares: "ClaseComprobante", "Transporte"...</summary>
    Task<ResultadoApi<IReadOnlyList<ItemTablaDto>>> ListarTablaAsync(string tipo, bool inactivos = false);
}

public sealed partial class ClienteApi : IApiCompras
{
    public Task<ResultadoApi<PaginaDto<ProveedorResumenDto>>> ProveedoresAsync(FiltroProveedoresDto f) => LeerAsync<PaginaDto<ProveedorResumenDto>>(
        "/proveedores" + Consulta(("texto", f.Texto), ("inactivos", f.Inactivos), ("pagina", f.Pagina), ("tamano", f.Tamano)));

    public Task<ResultadoApi<ProveedorDto>> ProveedorAsync(Guid id) => LeerAsync<ProveedorDto>($"/proveedores/{id}");

    public Task<ResultadoApi<ProveedorDto?>> ProveedorPorCodigoAsync(string codigo) =>
        ObtenerOpcionalAsync<ProveedorDto>($"/proveedores/codigo/{Uri.EscapeDataString(codigo.Trim())}");

    public Task<ResultadoApi<ProveedorDto>> GuardarProveedorAsync(Guid? id, GuardarProveedorDto datos) => GuardarAsync<ProveedorDto>("/proveedores", id, datos);

    public Task<ResultadoApi<ProveedorDto>> CambiarActivoProveedorAsync(Guid id, bool activo) =>
        MandarAsync<ProveedorDto>($"/proveedores/{id}/{(activo ? "reactivar" : "baja")}", null);
}
