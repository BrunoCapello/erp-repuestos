using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace ErpRepuestos.Infrastructure.Seguridad;

/// <summary>
/// Arma la identidad del usuario: nombre, roles, permisos de sus roles y si debe cambiar la clave.
/// </summary>
public sealed class FabricaPrincipalUsuario(
    UserManager<Usuario> usuarios, RoleManager<Rol> roles, IOptions<IdentityOptions> opciones)
    : UserClaimsPrincipalFactory<Usuario, Rol>(usuarios, roles, opciones)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(Usuario usuario)
    {
        var identidad = await base.GenerateClaimsAsync(usuario);
        identidad.AddClaim(new Claim(ClaimsErp.NombreCompleto, usuario.NombreCompleto));
        identidad.AddClaim(new Claim(ClaimsErp.DebeCambiarClave, usuario.DebeCambiarClave ? "true" : "false"));
        return identidad;
    }
}
