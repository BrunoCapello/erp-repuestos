using System.Security.Claims;
using ErpRepuestos.Infrastructure.Auditoria;

namespace ErpRepuestos.Api.Seguridad;

/// <summary>Toma el usuario del token de la petición; sin petición o sin login, es "sistema".</summary>
public sealed class UsuarioActualHttp(IHttpContextAccessor accesor) : IUsuarioActual
{
    public string Nombre =>
        accesor.HttpContext?.User.FindFirstValue(ClaimTypes.Name) ?? new UsuarioSistema().Nombre;
}
