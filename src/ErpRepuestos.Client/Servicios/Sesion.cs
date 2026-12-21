namespace ErpRepuestos.Client.Servicios;

/// <summary>Datos del usuario logueado, tal como los devuelve la API en /auth/yo.</summary>
public sealed record Sesion(
    string Usuario,
    string NombreCompleto,
    bool DebeCambiarClave,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Permisos,
    string Modo = "Blanco")
{
    public bool TienePermiso(string permiso) => Permisos.Contains(permiso);

    public bool TieneRol(string rol) => Roles.Contains(rol);
}

/// <summary>Resultado de llamar a la API: un valor, o un mensaje de error para mostrar.</summary>
public sealed record ResultadoApi<T>(T? Valor, string? Error)
{
    public bool Correcto => Error is null;

    public static ResultadoApi<T> Ok(T valor) => new(valor, null);

    public static ResultadoApi<T> Falla(string error) => new(default, error);
}
