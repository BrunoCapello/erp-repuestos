namespace ErpRepuestos.Contratos.Configuracion;

public sealed record UsuarioDto(
    Guid Id,
    string Usuario,
    string NombreCompleto,
    string Rol,
    bool Activo,
    bool Bloqueado,
    bool DebeCambiarClave,
    decimal? TopeDescuento,
    decimal? Comision = null);

public sealed record CrearUsuarioDto(
    string Usuario,
    string NombreCompleto,
    string Rol,
    string ClaveInicial,
    decimal? TopeDescuento,
    decimal? Comision = null);

/// <param name="Comision">Porcentaje de comisión sobre lo que vende. Vacío: no cobra comisión.</param>
public sealed record EditarUsuarioDto(string NombreCompleto, string Rol, decimal? TopeDescuento, decimal? Comision = null);

public sealed record ResetearClaveDto(string ClaveNueva);
