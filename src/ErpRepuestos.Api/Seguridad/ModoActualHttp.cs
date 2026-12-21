using System.Security.Claims;
using ErpRepuestos.Domain.Ventas;
using ErpRepuestos.Infrastructure.Seguridad;
using ErpRepuestos.Infrastructure.Ventas;

namespace ErpRepuestos.Api.Seguridad;

/// <summary>Toma el modo del token (lo pone /auth/modo). Sin el dato, es blanco.</summary>
public sealed class ModoActualHttp(IHttpContextAccessor accesor) : IModoActual
{
    public ModoTrabajo Modo =>
        Enum.TryParse<ModoTrabajo>(accesor.HttpContext?.User.FindFirstValue(ClaimsErp.Modo), out var modo) && Enum.IsDefined(modo)
            ? modo
            : ModoTrabajo.Blanco;
}
