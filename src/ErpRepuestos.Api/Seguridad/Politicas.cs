using System.Security.Claims;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Infrastructure.Seguridad;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;

namespace ErpRepuestos.Api.Seguridad;

public static class Politicas
{
    /// <summary>Solo pide estar logueado; la usan /auth/yo y /auth/cambiar-clave.</summary>
    public const string SoloAutenticado = "SoloAutenticado";

    /// <summary>Pide al menos uno de esos permisos, para lo que comparten varias pantallas.</summary>
    public static TBuilder RequiereAlguno<TBuilder>(this TBuilder ruta, params string[] permisos) where TBuilder : IEndpointConventionBuilder =>
        ruta.RequireAuthorization(p => p
            .AddAuthenticationSchemes(IdentityConstants.BearerScheme)
            .RequireAuthenticatedUser()
            .RequireAssertion(c => !c.User.HasClaim(ClaimsErp.DebeCambiarClave, "true"))
            .RequireClaim(ClaimsErp.Permiso, permisos));

    public static bool Tiene(this ClaimsPrincipal usuario, string permiso) => usuario.HasClaim(ClaimsErp.Permiso, permiso);

    public static bool VeCostos(this ClaimsPrincipal usuario) => Permisos.DeCostos.Any(usuario.Tiene);

    public static IServiceCollection AgregarSeguridad(this IServiceCollection services)
    {
        services.AddAuthentication(IdentityConstants.BearerScheme)
            .AddBearerToken(IdentityConstants.BearerScheme, o => o.BearerTokenExpiration = TimeSpan.FromHours(12));

        services.AddAuthorizationBuilder()
            // Por defecto: logueado y con la clave ya cambiada.
            .SetDefaultPolicy(new AuthorizationPolicyBuilder(IdentityConstants.BearerScheme)
                .RequireAuthenticatedUser()
                .RequireAssertion(c => !c.User.HasClaim(ClaimsErp.DebeCambiarClave, "true"))
                .Build())
            .AddPolicy(SoloAutenticado, p => p
                .AddAuthenticationSchemes(IdentityConstants.BearerScheme)
                .RequireAuthenticatedUser());

        // Una política por permiso: RequireAuthorization(Permisos.ArticulosEditar).
        foreach (var permiso in Permisos.Todos)
        {
            services.AddAuthorizationBuilder().AddPolicy(permiso, p => p
                .AddAuthenticationSchemes(IdentityConstants.BearerScheme)
                .RequireAuthenticatedUser()
                .RequireAssertion(c => !c.User.HasClaim(ClaimsErp.DebeCambiarClave, "true"))
                .RequireClaim(ClaimsErp.Permiso, permiso));
        }

        services.AddHttpContextAccessor();
        return services;
    }
}
