using Microsoft.AspNetCore.Identity;

namespace ErpRepuestos.Infrastructure.Seguridad;

/// <summary>
/// Rol de usuario. Sus permisos se guardan como claims de tipo <see cref="TipoClaimPermiso"/>.
/// </summary>
public class Rol : IdentityRole<Guid>
{
    public const string TipoClaimPermiso = "permiso";

    public Rol() => Id = Guid.CreateVersion7();

    public Rol(string nombre) : this() => Name = nombre;
}
