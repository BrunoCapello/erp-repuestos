using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Ventas;
using ErpRepuestos.Infrastructure.Comun;
using ErpRepuestos.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ErpRepuestos.Infrastructure.Ventas;

/// <summary>
/// Claves de los modos negro y gris (Ctrl+2). Cualquier usuario puede cambiar de modo si sabe la clave, como en el
/// sistema anterior. Las claves las carga el administrador y se guardan con hash: nadie las puede leer después.
/// </summary>
public sealed class ServicioModos(ErpDbContext contexto, TimeProvider reloj)
{
    private static readonly PasswordHasher<ClaveModo> Hasher = new();

    /// <summary>Devuelve null si la clave es correcta (o si se vuelve a blanco), o el mensaje de error.</summary>
    public async Task<Resultado<ModoTrabajo>> ValidarAsync(CambioModoDto pedido, CancellationToken ct = default)
    {
        if (!Enum.TryParse<ModoTrabajo>(pedido.Modo, ignoreCase: false, out var modo) || !Enum.IsDefined(modo))
        {
            return Resultado<ModoTrabajo>.Invalido("modo", "El modo tiene que ser Blanco, Negro o Gris.");
        }

        if (modo == ModoTrabajo.Blanco)
        {
            return Resultado<ModoTrabajo>.Ok(modo);
        }

        var guardada = await contexto.ClavesModo.AsNoTracking().FirstOrDefaultAsync(c => c.Modo == modo, ct);
        if (guardada is null)
        {
            return Resultado<ModoTrabajo>.Invalido("clave", "Todavía no se cargó la clave de ese modo (Configuración > Claves de modo).");
        }

        var verificacion = Hasher.VerifyHashedPassword(guardada, guardada.Hash, pedido.Clave ?? "");
        return verificacion == PasswordVerificationResult.Failed
            ? Resultado<ModoTrabajo>.Invalido("clave", "Clave incorrecta.")
            : Resultado<ModoTrabajo>.Ok(modo);
    }

    public async Task<EstadoClavesModoDto> EstadoAsync(CancellationToken ct = default)
    {
        var modos = await contexto.ClavesModo.Select(c => c.Modo).ToListAsync(ct);
        return new EstadoClavesModoDto(modos.Contains(ModoTrabajo.Negro), modos.Contains(ModoTrabajo.Gris));
    }

    public async Task<Resultado<EstadoClavesModoDto>> GuardarAsync(ClavesModoDto claves, CancellationToken ct = default)
    {
        if (claves.ClaveNegro is { Length: > 0 } negro && claves.ClaveGris is { Length: > 0 } gris && negro == gris)
        {
            return Resultado<EstadoClavesModoDto>.Invalido("claveGris", "Las claves de negro y gris tienen que ser distintas.");
        }

        foreach (var (modo, clave) in new[] { (ModoTrabajo.Negro, claves.ClaveNegro), (ModoTrabajo.Gris, claves.ClaveGris) })
        {
            if (string.IsNullOrEmpty(clave))
            {
                continue;
            }

            if (clave.Length is < 3 or > 50)
            {
                return Resultado<EstadoClavesModoDto>.Invalido(modo == ModoTrabajo.Negro ? "claveNegro" : "claveGris",
                    "La clave tiene que tener entre 3 y 50 caracteres.");
            }

            var fila = await contexto.ClavesModo.FirstOrDefaultAsync(c => c.Modo == modo, ct);
            if (fila is null)
            {
                fila = new ClaveModo { Modo = modo, Hash = "" };
                contexto.ClavesModo.Add(fila);
            }

            fila.Hash = Hasher.HashPassword(fila, clave);
            fila.ModificadaEn = reloj.GetUtcNow();
        }

        await contexto.SaveChangesAsync(ct);
        return Resultado<EstadoClavesModoDto>.Ok(await EstadoAsync(ct));
    }
}
