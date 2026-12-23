using System.Security.Claims;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Infrastructure.Seguridad;
using ErpRepuestos.Infrastructure.Ventas;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;

namespace ErpRepuestos.Api.Seguridad;

public static class EndpointsAuth
{
    public sealed record SolicitudIngreso(string Usuario, string Clave);

    public sealed record SolicitudCambioClave(string ClaveActual, string ClaveNueva);

    public sealed record Sesion(string Usuario, string NombreCompleto, bool DebeCambiarClave, IReadOnlyList<string> Roles, IReadOnlyList<string> Permisos,
        string Modo = "Blanco");

    public static void MapearAuth(this IEndpointRouteBuilder app)
    {
        var grupo = app.MapGroup("/auth");

        // Devuelve un token (accessToken) para usar en el header Authorization: Bearer ...
        grupo.MapPost("/ingresar", async Task<Results<SignInHttpResult, ProblemHttpResult>> (
            SolicitudIngreso solicitud, ServicioIngreso ingreso, IUserClaimsPrincipalFactory<Usuario> fabrica) =>
        {
            var (resultado, usuario) = await ingreso.IngresarAsync(solicitud.Usuario, solicitud.Clave);
            return resultado switch
            {
                ResultadoIngreso.Correcto => TypedResults.SignIn(await fabrica.CreateAsync(usuario!), authenticationScheme: IdentityConstants.BearerScheme),
                ResultadoIngreso.Bloqueado => TypedResults.Problem(
                    "El usuario está bloqueado por intentos fallidos. Probá de nuevo en 15 minutos o pedile al administrador que lo desbloquee.",
                    statusCode: StatusCodes.Status423Locked, title: "Usuario bloqueado"),
                _ => TypedResults.Problem("Usuario o clave incorrectos.", statusCode: StatusCodes.Status401Unauthorized, title: "No se pudo ingresar"),
            };
        }).AllowAnonymous();

        // Reglas de la clave, para mostrarlas antes de que el usuario elija una.
        grupo.MapGet("/reglas-clave", (PoliticaClaves politica) => TypedResults.Ok(new { descripcion = politica.Descripcion() }))
            .AllowAnonymous();

        grupo.MapGet("/yo", (ClaimsPrincipal usuario) => TypedResults.Ok(new Sesion(
            usuario.FindFirstValue(ClaimTypes.Name)!,
            usuario.FindFirstValue(ClaimsErp.NombreCompleto) ?? "",
            usuario.HasClaim(ClaimsErp.DebeCambiarClave, "true"),
            usuario.FindAll(ClaimTypes.Role).Select(c => c.Value).ToList(),
            usuario.FindAll(ClaimsErp.Permiso).Select(c => c.Value).Distinct().Order().ToList(),
            usuario.FindFirstValue(ClaimsErp.Modo) ?? "Blanco")))
            .RequireAuthorization(Politicas.SoloAutenticado);

        // Si sale bien devuelve un token nuevo, ya sin la marca de "debe cambiar la clave".
        grupo.MapPost("/cambiar-clave", async Task<Results<SignInHttpResult, ValidationProblem, UnauthorizedHttpResult>> (
            SolicitudCambioClave solicitud, ClaimsPrincipal principal, UserManager<Usuario> usuarios,
            ServicioIngreso ingreso, IUserClaimsPrincipalFactory<Usuario> fabrica) =>
        {
            var usuario = await usuarios.GetUserAsync(principal);
            if (usuario is null || !usuario.Activo)
            {
                return TypedResults.Unauthorized();
            }

            var resultado = await ingreso.CambiarClaveAsync(usuario, solicitud.ClaveActual, solicitud.ClaveNueva);
            if (!resultado.Succeeded)
            {
                return TypedResults.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["clave"] = resultado.Errors.Select(e => e.Description).ToArray(),
                });
            }

            // El token nuevo sigue en el modo en el que se estaba.
            var nuevo = await fabrica.CreateAsync(usuario);
            if (principal.FindFirst(ClaimsErp.Modo) is { } modo)
            {
                ((ClaimsIdentity)nuevo.Identity!).AddClaim(new Claim(ClaimsErp.Modo, modo.Value));
            }

            return TypedResults.SignIn(nuevo, authenticationScheme: IdentityConstants.BearerScheme);
        }).RequireAuthorization(Politicas.SoloAutenticado);

        // Ctrl+2: cambia el modo de trabajo con la clave del modo. Devuelve un token nuevo que lleva el modo.
        grupo.MapPost("/modo", async Task<Results<SignInHttpResult, ValidationProblem, UnauthorizedHttpResult>> (
            CambioModoDto pedido, ClaimsPrincipal principal, UserManager<Usuario> usuarios, ServicioModos modos,
            IUserClaimsPrincipalFactory<Usuario> fabrica) =>
        {
            var usuario = await usuarios.GetUserAsync(principal);
            if (usuario is null || !usuario.Activo)
            {
                return TypedResults.Unauthorized();
            }

            var resultado = await modos.ValidarAsync(pedido);
            if (!resultado.Correcto)
            {
                return TypedResults.ValidationProblem(resultado.Errores.ToDictionary());
            }

            var nuevo = await fabrica.CreateAsync(usuario);
            ((ClaimsIdentity)nuevo.Identity!).AddClaim(new Claim(ClaimsErp.Modo, resultado.Valor.ToString()));
            return TypedResults.SignIn(nuevo, authenticationScheme: IdentityConstants.BearerScheme);
        }).RequireAuthorization();
    }
}
