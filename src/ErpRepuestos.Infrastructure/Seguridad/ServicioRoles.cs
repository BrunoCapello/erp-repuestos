using System.Security.Claims;
using System.Text.Json;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Domain.Auditoria;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Infrastructure.Auditoria;
using ErpRepuestos.Infrastructure.Comun;
using ErpRepuestos.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ErpRepuestos.Infrastructure.Seguridad;

/// <summary>
/// Administración de roles y sus permisos. El rol Administrador está protegido: no se renombra,
/// no se borra y siempre tiene todos los permisos. Un rol con usuarios asignados no se puede borrar.
/// Los cambios de permisos se aplican a cada usuario la próxima vez que ingresa.
/// </summary>
public sealed class ServicioRoles(
    RoleManager<Rol> roles,
    ErpDbContext contexto,
    IUsuarioActual usuarioActual,
    TimeProvider reloj)
{
    public static IReadOnlyList<PermisoDto> Catalogo() =>
        Permisos.Catalogo.Select(p => new PermisoDto(p.Codigo, p.Modulo, p.Descripcion)).ToList();

    public async Task<IReadOnlyList<RolDto>> ListarAsync(CancellationToken ct = default)
    {
        var lista = await contexto.Roles.OrderBy(r => r.Name).ToListAsync(ct);
        var permisos = await contexto.RoleClaims
            .Where(c => c.ClaimType == Rol.TipoClaimPermiso)
            .Select(c => new { c.RoleId, c.ClaimValue })
            .ToListAsync(ct);
        var usuariosPorRol = await contexto.UserRoles
            .GroupBy(ur => ur.RoleId)
            .Select(g => new { g.Key, Cantidad = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Cantidad, ct);

        return lista.Select(r => ADto(
                r,
                permisos.Where(p => p.RoleId == r.Id).Select(p => p.ClaimValue!),
                usuariosPorRol.GetValueOrDefault(r.Id)))
            .ToList();
    }

    public async Task<Resultado<RolDto>> CrearAsync(GuardarRolDto datos)
    {
        var (nombre, permisos, error) = Validar(datos);
        if (error is not null)
        {
            return error;
        }

        if (await roles.RoleExistsAsync(nombre))
        {
            return Resultado<RolDto>.Invalido("nombre", $"Ya existe el rol '{nombre}'.");
        }

        var rol = new Rol(nombre);
        await using var transaccion = await contexto.Database.BeginTransactionAsync();
        Verificar(await roles.CreateAsync(rol));
        foreach (var permiso in permisos)
        {
            Verificar(await roles.AddClaimAsync(rol, new Claim(Rol.TipoClaimPermiso, permiso)));
        }

        await AuditarAsync(rol, AccionAuditoria.Alta, new
        {
            Nombre = new { despues = nombre },
            Permisos = new { despues = permisos },
        });
        await transaccion.CommitAsync();

        return Resultado<RolDto>.Ok(ADto(rol, permisos, 0));
    }

    public async Task<Resultado<RolDto>> EditarAsync(Guid id, GuardarRolDto datos)
    {
        var rol = await roles.FindByIdAsync(id.ToString());
        if (rol is null)
        {
            return Resultado<RolDto>.NoEncontrado();
        }

        if (EsProtegido(rol))
        {
            return Resultado<RolDto>.Invalido("nombre", "El rol Administrador no se modifica: siempre tiene todos los permisos.");
        }

        var (nombre, permisos, error) = Validar(datos);
        if (error is not null)
        {
            return error;
        }

        if (!string.Equals(nombre, rol.Name, StringComparison.OrdinalIgnoreCase) && await roles.RoleExistsAsync(nombre))
        {
            return Resultado<RolDto>.Invalido("nombre", $"Ya existe el rol '{nombre}'.");
        }

        var actuales = (await roles.GetClaimsAsync(rol)).Where(c => c.Type == Rol.TipoClaimPermiso).ToList();
        var antes = actuales.Select(c => c.Value).Order().ToList();
        var cambios = new Dictionary<string, object>();
        if (rol.Name != nombre)
        {
            cambios["Nombre"] = new { antes = rol.Name, despues = nombre };
        }

        var agregados = permisos.Except(antes).ToList();
        var quitados = antes.Except(permisos).ToList();
        if (agregados.Count > 0 || quitados.Count > 0)
        {
            cambios["Permisos"] = new { agregados, quitados };
        }

        if (cambios.Count > 0)
        {
            await using var transaccion = await contexto.Database.BeginTransactionAsync();
            if (rol.Name != nombre)
            {
                Verificar(await roles.SetRoleNameAsync(rol, nombre));
                Verificar(await roles.UpdateAsync(rol));
            }

            foreach (var claim in actuales.Where(c => quitados.Contains(c.Value)))
            {
                Verificar(await roles.RemoveClaimAsync(rol, claim));
            }

            foreach (var permiso in agregados)
            {
                Verificar(await roles.AddClaimAsync(rol, new Claim(Rol.TipoClaimPermiso, permiso)));
            }

            await AuditarAsync(rol, AccionAuditoria.Modificacion, cambios);
            await transaccion.CommitAsync();
        }

        var cantidad = await contexto.UserRoles.CountAsync(ur => ur.RoleId == rol.Id);
        return Resultado<RolDto>.Ok(ADto(rol, permisos, cantidad));
    }

    public async Task<Resultado<bool>> BorrarAsync(Guid id)
    {
        var rol = await roles.FindByIdAsync(id.ToString());
        if (rol is null)
        {
            return Resultado<bool>.NoEncontrado();
        }

        if (EsProtegido(rol))
        {
            return Resultado<bool>.Invalido("rol", "El rol Administrador no se puede borrar.");
        }

        var cantidad = await contexto.UserRoles.CountAsync(ur => ur.RoleId == rol.Id);
        if (cantidad > 0)
        {
            return Resultado<bool>.Invalido("rol",
                $"El rol tiene {cantidad} usuario(s) asignado(s). Pasalos a otro rol antes de borrarlo.");
        }

        var permisos = (await roles.GetClaimsAsync(rol)).Where(c => c.Type == Rol.TipoClaimPermiso).Select(c => c.Value).Order().ToList();
        await using var transaccion = await contexto.Database.BeginTransactionAsync();
        Verificar(await roles.DeleteAsync(rol));
        await AuditarAsync(rol, AccionAuditoria.Baja, new
        {
            Nombre = new { antes = rol.Name },
            Permisos = new { antes = permisos },
        });
        await transaccion.CommitAsync();
        return Resultado<bool>.Ok(true);
    }

    private static bool EsProtegido(Rol rol) => rol.Name == RolesPredefinidos.Administrador;

    private static (string Nombre, List<string> Permisos, Resultado<RolDto>? Error) Validar(GuardarRolDto datos)
    {
        var nombre = datos.Nombre?.Trim() ?? "";
        if (nombre.Length is < 3 or > 50)
        {
            return (nombre, [], Resultado<RolDto>.Invalido("nombre", "El nombre del rol tiene que tener entre 3 y 50 caracteres."));
        }

        var pedidos = (datos.Permisos ?? []).Distinct().ToList();
        var desconocidos = pedidos.Except(Permisos.Todos).ToList();
        if (desconocidos.Count > 0)
        {
            return (nombre, [], Resultado<RolDto>.Invalido("permisos", $"Permisos desconocidos: {string.Join(", ", desconocidos)}."));
        }

        if (pedidos.Count == 0)
        {
            return (nombre, [], Resultado<RolDto>.Invalido("permisos", "Elegí al menos un permiso."));
        }

        return (nombre, pedidos.Order().ToList(), null);
    }

    private static void Verificar(IdentityResult resultado)
    {
        if (!resultado.Succeeded)
        {
            throw new InvalidOperationException(string.Join("; ", resultado.Errors.Select(e => e.Description)));
        }
    }

    private async Task AuditarAsync(Rol rol, AccionAuditoria accion, object cambios)
    {
        contexto.Auditoria.Add(new RegistroAuditoria
        {
            Fecha = reloj.GetUtcNow(),
            Usuario = usuarioActual.Nombre,
            Accion = accion,
            Entidad = nameof(Rol),
            EntidadId = rol.Id.ToString(),
            Cambios = JsonSerializer.Serialize(cambios),
        });
        await contexto.SaveChangesAsync();
    }

    private static RolDto ADto(Rol rol, IEnumerable<string> permisos, int cantidadUsuarios) => new(
        rol.Id, rol.Name!, Permisos.Todos.Where(permisos.Contains).ToList(), cantidadUsuarios, EsProtegido(rol));
}
