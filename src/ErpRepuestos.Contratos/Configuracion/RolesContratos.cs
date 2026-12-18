namespace ErpRepuestos.Contratos.Configuracion;

/// <param name="Protegido">El rol Administrador: no se renombra, no se borra y tiene siempre todos los permisos.</param>
public sealed record RolDto(Guid Id, string Nombre, IReadOnlyList<string> Permisos, int CantidadUsuarios, bool Protegido);

public sealed record GuardarRolDto(string Nombre, IReadOnlyList<string> Permisos);

public sealed record PermisoDto(string Codigo, string Modulo, string Descripcion);
