using ErpRepuestos.Contratos.Configuracion;

namespace ErpRepuestos.Client.Servicios;

/// <summary>Administración de usuarios (requiere el permiso configuracion.usuarios).</summary>
public interface IApiUsuarios
{
    Task<ResultadoApi<IReadOnlyList<UsuarioDto>>> ListarUsuariosAsync();

    Task<ResultadoApi<IReadOnlyList<string>>> ListarRolesAsync();

    Task<ResultadoApi<UsuarioDto>> CrearUsuarioAsync(CrearUsuarioDto datos);

    Task<ResultadoApi<UsuarioDto>> EditarUsuarioAsync(Guid id, EditarUsuarioDto datos);

    Task<ResultadoApi<UsuarioDto>> DarDeBajaUsuarioAsync(Guid id);

    Task<ResultadoApi<UsuarioDto>> ReactivarUsuarioAsync(Guid id);

    Task<ResultadoApi<UsuarioDto>> ResetearClaveAsync(Guid id, string claveNueva);

    Task<ResultadoApi<UsuarioDto>> DesbloquearUsuarioAsync(Guid id);
}
