using System.Security.Claims;
using ErpRepuestos.Domain.Inventario;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Infrastructure.Seguridad;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ErpRepuestos.Infrastructure.Persistencia;

/// <summary>
/// Aplica las migraciones pendientes y crea los datos mínimos: roles predefinidos
/// con sus permisos y el depósito central. Se puede correr varias veces sin duplicar nada.
/// </summary>
public sealed class InicializadorDatos(ErpDbContext contexto, RoleManager<Rol> roles)
{
    public const string DepositoCentral = "Depósito central";

    public async Task EjecutarAsync(CancellationToken ct = default)
    {
        await contexto.Database.MigrateAsync(ct);

        foreach (var (nombreRol, permisos) in RolesPredefinidos.PermisosIniciales)
        {
            if (await roles.FindByNameAsync(nombreRol) is not null)
            {
                continue;
            }

            var rol = new Rol(nombreRol);
            ValidarResultado(await roles.CreateAsync(rol));
            foreach (var permiso in permisos)
            {
                ValidarResultado(await roles.AddClaimAsync(rol, new Claim(Rol.TipoClaimPermiso, permiso)));
            }
        }

        if (!await contexto.Depositos.AnyAsync(ct))
        {
            contexto.Depositos.Add(new Deposito { Nombre = DepositoCentral });
            await contexto.SaveChangesAsync(ct);
        }
    }

    private static void ValidarResultado(IdentityResult resultado)
    {
        if (!resultado.Succeeded)
        {
            throw new InvalidOperationException(string.Join("; ", resultado.Errors.Select(e => e.Description)));
        }
    }
}
