using System.Security.Claims;
using ErpRepuestos.Domain.Inventario;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Infrastructure.Seguridad;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ErpRepuestos.Infrastructure.Persistencia;

/// <summary>
/// Aplica las migraciones pendientes y crea los datos mínimos: roles predefinidos
/// con sus permisos, el depósito central y, si no hay ningún usuario, el administrador
/// inicial (que tiene que cambiar la clave al entrar). Se puede correr varias veces sin duplicar nada.
/// </summary>
public sealed class InicializadorDatos(ErpDbContext contexto, RoleManager<Rol> roles, UserManager<Usuario> usuarios)
{
    public const string DepositoCentral = "Depósito central";
    public const string UsuarioAdministrador = "admin";

    /// <param name="claveAdministradorInicial">
    /// Clave del usuario "admin" si hay que crearlo. Solo se usa en la primera instalación.
    /// </param>
    public async Task EjecutarAsync(string? claveAdministradorInicial, CancellationToken ct = default)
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

        if (!usuarios.Users.Any())
        {
            if (string.IsNullOrWhiteSpace(claveAdministradorInicial))
            {
                throw new InvalidOperationException(
                    "No hay usuarios. Configurar 'Erp:ClaveAdministradorInicial' para crear el usuario admin.");
            }

            var admin = new Usuario { UserName = UsuarioAdministrador, NombreCompleto = "Administrador" };
            ValidarResultado(await usuarios.CreateAsync(admin, claveAdministradorInicial));
            ValidarResultado(await usuarios.AddToRoleAsync(admin, RolesPredefinidos.Administrador));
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
