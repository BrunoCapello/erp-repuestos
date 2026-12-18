using ErpRepuestos.Contratos.Configuracion;

namespace ErpRepuestos.Client.Servicios;

/// <summary>Administración de roles (requiere el permiso configuracion.roles).</summary>
public interface IApiRoles
{
    Task<ResultadoApi<IReadOnlyList<RolDto>>> ListarRolesConPermisosAsync();

    Task<ResultadoApi<IReadOnlyList<PermisoDto>>> CatalogoDePermisosAsync();

    Task<ResultadoApi<RolDto>> CrearRolAsync(GuardarRolDto datos);

    Task<ResultadoApi<RolDto>> EditarRolAsync(Guid id, GuardarRolDto datos);

    Task<ResultadoApi<bool>> BorrarRolAsync(Guid id);
}
