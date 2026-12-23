using System.Security.Claims;
using ErpRepuestos.Domain.Configuracion;
using ErpRepuestos.Domain.Inventario;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Infrastructure.Seguridad;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ErpRepuestos.Infrastructure.Persistencia;

/// <summary>
/// Aplica las migraciones pendientes y crea los datos mínimos: roles predefinidos
/// con sus permisos (al administrador se le suman los permisos nuevos), el depósito central y, si no hay ningún usuario, el administrador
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
            if (await roles.FindByNameAsync(nombreRol) is { } existente)
            {
                // El administrador siempre tiene todos los permisos, incluidos los que se agregan en versiones nuevas.
                if (nombreRol == RolesPredefinidos.Administrador)
                {
                    var actuales = (await roles.GetClaimsAsync(existente))
                        .Where(c => c.Type == Rol.TipoClaimPermiso).Select(c => c.Value).ToHashSet();
                    foreach (var faltante in permisos.Where(p => !actuales.Contains(p)))
                    {
                        ValidarResultado(await roles.AddClaimAsync(existente, new Claim(Rol.TipoClaimPermiso, faltante)));
                    }
                }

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
            contexto.Depositos.Add(new Deposito { Nombre = DepositoCentral, Principal = true });
            await contexto.SaveChangesAsync(ct);
        }

        await SembrarTablaAsync(TipoTabla.ClaseComprobante, "Bienes de cambio", ct);
        await SembrarTablaAsync(TipoTabla.CuentaContable, "Ventas", ct);
        await SembrarTablaAsync(TipoTabla.Transporte, "Propio", ct);
        await SembrarBancosAsync(ct);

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

    /// <summary>Primera opción de una tabla auxiliar vacía, elegida por defecto. Si ya hay algo cargado, no toca nada.</summary>
    private async Task SembrarTablaAsync(TipoTabla tipo, string nombre, CancellationToken ct)
    {
        if (!await contexto.TablasAuxiliares.AnyAsync(t => t.Tipo == tipo, ct))
        {
            contexto.TablasAuxiliares.Add(new ItemTabla { Tipo = tipo, Codigo = "1", Nombre = nombre, PorDefecto = true });
            await contexto.SaveChangesAsync(ct);
        }
    }

    /// <summary>Los bancos más usados, para no escribirlos al cargar un cheque. Se cambian en Tablas auxiliares.</summary>
    private async Task SembrarBancosAsync(CancellationToken ct)
    {
        if (await contexto.TablasAuxiliares.AnyAsync(t => t.Tipo == TipoTabla.Banco, ct))
        {
            return;
        }

        // Con el número que les da el Banco Central, el mismo que va impreso en el cheque. Mercado Pago no es un banco.
        (string? Codigo, string Nombre)[] bancos =
        [
            ("011", "Nación"), ("014", "Provincia de Buenos Aires"), ("029", "Ciudad"), ("007", "Galicia"), ("072", "Santander"), ("017", "BBVA"), ("285", "Macro"),
            ("191", "Credicoop"), ("015", "ICBC"), ("034", "Patagonia"), ("027", "Supervielle"), ("299", "Comafi"), ("044", "Hipotecario"), ("020", "Bancor (Córdoba)"),
            (null, "Mercado Pago"),
        ];
        contexto.TablasAuxiliares.AddRange(bancos.Select(b => new ItemTabla { Tipo = TipoTabla.Banco, Codigo = b.Codigo, Nombre = b.Nombre }));
        await contexto.SaveChangesAsync(ct);
    }

    private static void ValidarResultado(IdentityResult resultado)
    {
        if (!resultado.Succeeded)
        {
            throw new InvalidOperationException(string.Join("; ", resultado.Errors.Select(e => e.Description)));
        }
    }
}
