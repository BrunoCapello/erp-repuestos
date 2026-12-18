namespace ErpRepuestos.Domain.Auditoria;

/// <summary>
/// Una línea del log de seguridad: quién hizo qué, sobre qué registro y cuándo.
/// Solo se agregan registros; nunca se modifican ni se borran.
/// </summary>
public class RegistroAuditoria
{
    public long Id { get; set; }

    public DateTimeOffset Fecha { get; set; }

    /// <summary>Usuario que hizo el cambio, o "sistema" si fue un proceso automático.</summary>
    public required string Usuario { get; set; }

    public required AccionAuditoria Accion { get; set; }

    /// <summary>Nombre de la entidad afectada, por ejemplo "Articulo".</summary>
    public required string Entidad { get; set; }

    public required string EntidadId { get; set; }

    /// <summary>Valores cambiados en formato JSON: { "Campo": { "antes": x, "despues": y } }.</summary>
    public string? Cambios { get; set; }
}

public enum AccionAuditoria
{
    Alta = 1,
    Modificacion = 2,
    Baja = 3,

    // Eventos de seguridad (la entidad es el usuario).
    IngresoCorrecto = 10,
    IngresoFallido = 11,
    UsuarioBloqueado = 12,
    CambioDeClave = 13,
    ReseteoDeClave = 14,
    Desbloqueo = 15,
}
