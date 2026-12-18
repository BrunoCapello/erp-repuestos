namespace ErpRepuestos.Contratos.Configuracion;

public sealed record UsuarioDto(
    Guid Id,
    string Usuario,
    string NombreCompleto,
    string Rol,
    bool Activo,
    bool Bloqueado,
    bool DebeCambiarClave,
    decimal? TopeDescuento);

public sealed record CrearUsuarioDto(
    string Usuario,
    string NombreCompleto,
    string Rol,
    string ClaveInicial,
    decimal? TopeDescuento);

public sealed record EditarUsuarioDto(string NombreCompleto, string Rol, decimal? TopeDescuento);

public sealed record ResetearClaveDto(string ClaveNueva);
