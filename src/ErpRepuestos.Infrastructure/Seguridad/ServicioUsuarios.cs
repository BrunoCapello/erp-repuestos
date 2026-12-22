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
/// Administración de usuarios: alta, edición, baja, reseteo de clave y desbloqueo.
/// Cada operación queda en la auditoría. Siempre tiene que quedar al menos un administrador activo.
/// </summary>
public sealed class ServicioUsuarios(
    UserManager<Usuario> usuarios,
    RoleManager<Rol> roles,
    ErpDbContext contexto,
    IUsuarioActual usuarioActual,
    TimeProvider reloj)
{
    public async Task<IReadOnlyList<UsuarioDto>> ListarAsync(CancellationToken ct = default)
    {
        var ahora = reloj.GetUtcNow();
        var filas = await (
            from u in contexto.Users
            join ur in contexto.UserRoles on u.Id equals ur.UserId into urs
            from ur in urs.DefaultIfEmpty()
            join r in contexto.Roles on ur.RoleId equals r.Id into rs
            from r in rs.DefaultIfEmpty()
            orderby u.UserName
            select new { u, Rol = r == null ? "" : r.Name })
            .ToListAsync(ct);

        return filas.Select(f => ADto(f.u, f.Rol ?? "", ahora)).ToList();
    }

    public async Task<IReadOnlyList<string>> NombresDeRolesAsync(CancellationToken ct = default) =>
        await contexto.Roles.OrderBy(r => r.Name).Select(r => r.Name!).ToListAsync(ct);

    public async Task<Resultado<UsuarioDto>> CrearAsync(CrearUsuarioDto datos)
    {
        var validacion = await ValidarAsync(datos.NombreCompleto, datos.Rol, datos.TopeDescuento, datos.Comision);
        if (validacion is not null)
        {
            return validacion;
        }

        if (string.IsNullOrWhiteSpace(datos.Usuario) || datos.Usuario.Trim().Length is < 3 or > 50)
        {
            return Resultado<UsuarioDto>.Invalido("usuario", "El usuario tiene que tener entre 3 y 50 caracteres.");
        }

        var usuario = new Usuario
        {
            UserName = datos.Usuario.Trim().ToLowerInvariant(),
            NombreCompleto = datos.NombreCompleto.Trim(),
            TopeDescuento = datos.TopeDescuento,
            Comision = datos.Comision,
            EsVendedor = datos.EsVendedor,
            DebeCambiarClave = true,
        };
        if (usuario.EsVendedor)
        {
            usuario.CodigoVendedor = await ProximoCodigoVendedorAsync();
        }

        await using var transaccion = await contexto.Database.BeginTransactionAsync();
        var creado = await usuarios.CreateAsync(usuario, datos.ClaveInicial);
        if (!creado.Succeeded)
        {
            return Invalido(creado);
        }

        await usuarios.AddToRoleAsync(usuario, datos.Rol);
        await AuditarAsync(usuario, AccionAuditoria.Alta, new
        {
            Usuario = new { despues = usuario.UserName },
            NombreCompleto = new { despues = usuario.NombreCompleto },
            Rol = new { despues = datos.Rol },
            TopeDescuento = new { despues = usuario.TopeDescuento },
            Comision = new { despues = usuario.Comision },
            EsVendedor = new { despues = usuario.EsVendedor },
        });
        await transaccion.CommitAsync();

        return Resultado<UsuarioDto>.Ok(ADto(usuario, datos.Rol, reloj.GetUtcNow()));
    }

    public async Task<Resultado<UsuarioDto>> EditarAsync(Guid id, EditarUsuarioDto datos)
    {
        var usuario = await usuarios.FindByIdAsync(id.ToString());
        if (usuario is null)
        {
            return Resultado<UsuarioDto>.NoEncontrado();
        }

        var validacion = await ValidarAsync(datos.NombreCompleto, datos.Rol, datos.TopeDescuento, datos.Comision);
        if (validacion is not null)
        {
            return validacion;
        }

        var rolAnterior = await RolDeAsync(usuario);
        if (rolAnterior == RolesPredefinidos.Administrador && datos.Rol != RolesPredefinidos.Administrador
            && await EsUltimoAdministradorActivoAsync(usuario))
        {
            return Resultado<UsuarioDto>.Invalido("rol", "Es el único administrador activo: no se le puede cambiar el rol.");
        }

        var cambios = new Dictionary<string, object>();
        Registrar(cambios, "NombreCompleto", usuario.NombreCompleto, datos.NombreCompleto.Trim());
        Registrar(cambios, "Rol", rolAnterior, datos.Rol);
        Registrar(cambios, "TopeDescuento", usuario.TopeDescuento, datos.TopeDescuento);
        Registrar(cambios, "Comision", usuario.Comision, datos.Comision);
        Registrar(cambios, "EsVendedor", usuario.EsVendedor, datos.EsVendedor);

        await using var transaccion = await contexto.Database.BeginTransactionAsync();
        usuario.NombreCompleto = datos.NombreCompleto.Trim();
        usuario.TopeDescuento = datos.TopeDescuento;
        usuario.Comision = datos.Comision;
        usuario.EsVendedor = datos.EsVendedor;
        if (usuario.EsVendedor && usuario.CodigoVendedor is null)
        {
            usuario.CodigoVendedor = await ProximoCodigoVendedorAsync();
        }

        await usuarios.UpdateAsync(usuario);
        if (rolAnterior != datos.Rol)
        {
            if (rolAnterior.Length > 0)
            {
                await usuarios.RemoveFromRoleAsync(usuario, rolAnterior);
            }

            await usuarios.AddToRoleAsync(usuario, datos.Rol);
        }

        if (cambios.Count > 0)
        {
            await AuditarAsync(usuario, AccionAuditoria.Modificacion, cambios);
        }

        await transaccion.CommitAsync();
        return Resultado<UsuarioDto>.Ok(ADto(usuario, datos.Rol, reloj.GetUtcNow()));
    }

    public async Task<Resultado<UsuarioDto>> DarDeBajaAsync(Guid id)
    {
        var usuario = await usuarios.FindByIdAsync(id.ToString());
        if (usuario is null)
        {
            return Resultado<UsuarioDto>.NoEncontrado();
        }

        if (string.Equals(usuario.UserName, usuarioActual.Nombre, StringComparison.OrdinalIgnoreCase))
        {
            return Resultado<UsuarioDto>.Invalido("usuario", "No podés darte de baja a vos mismo.");
        }

        var rol = await RolDeAsync(usuario);
        if (rol == RolesPredefinidos.Administrador && await EsUltimoAdministradorActivoAsync(usuario))
        {
            return Resultado<UsuarioDto>.Invalido("usuario", "Es el único administrador activo: no se puede dar de baja.");
        }

        return await CambiarActivoAsync(usuario, rol, activo: false);
    }

    public async Task<Resultado<UsuarioDto>> ReactivarAsync(Guid id)
    {
        var usuario = await usuarios.FindByIdAsync(id.ToString());
        return usuario is null
            ? Resultado<UsuarioDto>.NoEncontrado()
            : await CambiarActivoAsync(usuario, await RolDeAsync(usuario), activo: true);
    }

    /// <summary>
    /// Pone una clave temporal que el usuario va a tener que cambiar al entrar. También lo desbloquea.
    /// El administrador nunca ve la clave anterior.
    /// </summary>
    public async Task<Resultado<UsuarioDto>> ResetearClaveAsync(Guid id, string claveNueva)
    {
        var usuario = await usuarios.FindByIdAsync(id.ToString());
        if (usuario is null)
        {
            return Resultado<UsuarioDto>.NoEncontrado();
        }

        foreach (var validador in usuarios.PasswordValidators)
        {
            var valida = await validador.ValidateAsync(usuarios, usuario, claveNueva);
            if (!valida.Succeeded)
            {
                return Invalido(valida);
            }
        }

        await using var transaccion = await contexto.Database.BeginTransactionAsync();
        // Dentro de la transacción: si algo falla, el usuario conserva la clave anterior.
        await usuarios.RemovePasswordAsync(usuario);
        var reseteo = await usuarios.AddPasswordAsync(usuario, claveNueva);
        if (!reseteo.Succeeded)
        {
            return Invalido(reseteo);
        }

        usuario.DebeCambiarClave = true;
        await usuarios.UpdateAsync(usuario);
        await usuarios.SetLockoutEndDateAsync(usuario, null);
        await usuarios.ResetAccessFailedCountAsync(usuario);
        await AuditarAsync(usuario, AccionAuditoria.ReseteoDeClave, null);
        await transaccion.CommitAsync();

        return Resultado<UsuarioDto>.Ok(ADto(usuario, await RolDeAsync(usuario), reloj.GetUtcNow()));
    }

    public async Task<Resultado<UsuarioDto>> DesbloquearAsync(Guid id)
    {
        var usuario = await usuarios.FindByIdAsync(id.ToString());
        if (usuario is null)
        {
            return Resultado<UsuarioDto>.NoEncontrado();
        }

        await using var transaccion = await contexto.Database.BeginTransactionAsync();
        await usuarios.SetLockoutEndDateAsync(usuario, null);
        await usuarios.ResetAccessFailedCountAsync(usuario);
        await AuditarAsync(usuario, AccionAuditoria.Desbloqueo, null);
        await transaccion.CommitAsync();

        return Resultado<UsuarioDto>.Ok(ADto(usuario, await RolDeAsync(usuario), reloj.GetUtcNow()));
    }

    private async Task<Resultado<UsuarioDto>> CambiarActivoAsync(Usuario usuario, string rol, bool activo)
    {
        if (usuario.Activo == activo)
        {
            return Resultado<UsuarioDto>.Ok(ADto(usuario, rol, reloj.GetUtcNow()));
        }

        await using var transaccion = await contexto.Database.BeginTransactionAsync();
        usuario.Activo = activo;
        await usuarios.UpdateAsync(usuario);
        await AuditarAsync(usuario, activo ? AccionAuditoria.Modificacion : AccionAuditoria.Baja,
            new { Activo = new { antes = !activo, despues = activo } });
        await transaccion.CommitAsync();

        return Resultado<UsuarioDto>.Ok(ADto(usuario, rol, reloj.GetUtcNow()));
    }

    private async Task<Resultado<UsuarioDto>?> ValidarAsync(string nombreCompleto, string rol, decimal? tope, decimal? comision)
    {
        if (string.IsNullOrWhiteSpace(nombreCompleto) || nombreCompleto.Trim().Length > 100)
        {
            return Resultado<UsuarioDto>.Invalido("nombreCompleto", "El nombre es obligatorio (hasta 100 caracteres).");
        }

        if (!await roles.RoleExistsAsync(rol))
        {
            return Resultado<UsuarioDto>.Invalido("rol", $"El rol '{rol}' no existe.");
        }

        if (tope is < 0 or > 100)
        {
            return Resultado<UsuarioDto>.Invalido("topeDescuento", "El tope de descuento tiene que estar entre 0 y 100 %.");
        }

        if (comision is < 0 or > 100)
        {
            return Resultado<UsuarioDto>.Invalido("comision", "La comisión tiene que estar entre 0 y 100 %.");
        }

        return null;
    }

    /// <summary>Vendedores activos, por código, para el combo de la factura.</summary>
    public async Task<IReadOnlyList<VendedorDto>> VendedoresAsync(CancellationToken ct = default) =>
        await contexto.Users.AsNoTracking()
            .Where(u => u.EsVendedor && u.Activo && u.CodigoVendedor != null)
            .OrderBy(u => u.CodigoVendedor)
            .Select(u => new VendedorDto(u.UserName!, u.CodigoVendedor!, u.NombreCompleto))
            .ToListAsync(ct);

    /// <summary>El siguiente al mayor, con 5 dígitos (00002), como en el sistema anterior. Un código no se reutiliza.</summary>
    private async Task<string> ProximoCodigoVendedorAsync()
    {
        var codigos = await contexto.Users.Where(u => u.CodigoVendedor != null).Select(u => u.CodigoVendedor!).ToListAsync();
        var mayor = codigos.Select(c => int.TryParse(c, out var n) ? n : 0).DefaultIfEmpty(0).Max();
        return (mayor + 1).ToString("00000");
    }

    private async Task<string> RolDeAsync(Usuario usuario) =>
        (await usuarios.GetRolesAsync(usuario)).FirstOrDefault() ?? "";

    private async Task<bool> EsUltimoAdministradorActivoAsync(Usuario usuario)
    {
        var admins = await usuarios.GetUsersInRoleAsync(RolesPredefinidos.Administrador);
        return admins.Count(a => a.Activo && a.Id != usuario.Id) == 0;
    }

    private async Task AuditarAsync(Usuario usuario, AccionAuditoria accion, object? cambios)
    {
        contexto.Auditoria.Add(new RegistroAuditoria
        {
            Fecha = reloj.GetUtcNow(),
            Usuario = usuarioActual.Nombre,
            Accion = accion,
            Entidad = nameof(Usuario),
            EntidadId = usuario.Id.ToString(),
            Cambios = cambios is null ? null : JsonSerializer.Serialize(cambios),
        });
        await contexto.SaveChangesAsync();
    }

    private static void Registrar<T>(Dictionary<string, object> cambios, string campo, T antes, T despues)
    {
        if (!Equals(antes, despues))
        {
            cambios[campo] = new { antes, despues };
        }
    }

    private static Resultado<UsuarioDto> Invalido(IdentityResult resultado) =>
        Resultado<UsuarioDto>.Invalido(
            resultado.Errors.Any(e => e.Code.Contains("UserName")) ? "usuario" : "clave",
            resultado.Errors.Select(e => e.Description).ToArray());

    private static UsuarioDto ADto(Usuario u, string rol, DateTimeOffset ahora) => new(
        u.Id, u.UserName!, u.NombreCompleto, rol, u.Activo,
        Bloqueado: u.LockoutEnd is { } fin && fin > ahora,
        u.DebeCambiarClave, u.TopeDescuento, u.Comision, u.EsVendedor, u.CodigoVendedor);
}
