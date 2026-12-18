using ErpRepuestos.Domain.Auditoria;
using ErpRepuestos.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Identity;

namespace ErpRepuestos.Infrastructure.Seguridad;

public enum ResultadoIngreso
{
    Correcto,
    CredencialesInvalidas,
    Bloqueado,
}

/// <summary>
/// Valida usuario y clave, aplica el bloqueo por intentos fallidos y deja todo en la auditoría.
/// Nunca dice si lo que falló fue el usuario o la clave.
/// </summary>
public sealed class ServicioIngreso(UserManager<Usuario> usuarios, ErpDbContext contexto, TimeProvider reloj)
{
    public async Task<(ResultadoIngreso Resultado, Usuario? Usuario)> IngresarAsync(string nombreUsuario, string clave)
    {
        var usuario = await usuarios.FindByNameAsync(nombreUsuario);
        if (usuario is null || !usuario.Activo)
        {
            return (ResultadoIngreso.CredencialesInvalidas, null);
        }

        if (await usuarios.IsLockedOutAsync(usuario))
        {
            await RegistrarAsync(usuario, AccionAuditoria.IngresoFallido, "Usuario bloqueado");
            return (ResultadoIngreso.Bloqueado, null);
        }

        if (!await usuarios.CheckPasswordAsync(usuario, clave))
        {
            await usuarios.AccessFailedAsync(usuario);
            var bloqueado = await usuarios.IsLockedOutAsync(usuario);
            await RegistrarAsync(usuario, bloqueado ? AccionAuditoria.UsuarioBloqueado : AccionAuditoria.IngresoFallido, null);
            return (bloqueado ? ResultadoIngreso.Bloqueado : ResultadoIngreso.CredencialesInvalidas, null);
        }

        await usuarios.ResetAccessFailedCountAsync(usuario);
        await RegistrarAsync(usuario, AccionAuditoria.IngresoCorrecto, null);
        return (ResultadoIngreso.Correcto, usuario);
    }

    public async Task<IdentityResult> CambiarClaveAsync(Usuario usuario, string claveActual, string claveNueva)
    {
        var resultado = await usuarios.ChangePasswordAsync(usuario, claveActual, claveNueva);
        if (resultado.Succeeded)
        {
            usuario.DebeCambiarClave = false;
            await usuarios.UpdateAsync(usuario);
            await RegistrarAsync(usuario, AccionAuditoria.CambioDeClave, null);
        }

        return resultado;
    }

    private async Task RegistrarAsync(Usuario usuario, AccionAuditoria accion, string? detalle)
    {
        contexto.Auditoria.Add(new RegistroAuditoria
        {
            Fecha = reloj.GetUtcNow(),
            Usuario = usuario.UserName!,
            Accion = accion,
            Entidad = nameof(Usuario),
            EntidadId = usuario.Id.ToString(),
            Cambios = detalle is null ? null : System.Text.Json.JsonSerializer.Serialize(new { detalle }),
        });
        await contexto.SaveChangesAsync();
    }
}
