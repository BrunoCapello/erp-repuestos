namespace ErpRepuestos.Domain.Comun;

/// <summary>
/// Base de las entidades del sistema. Nunca se borran: se dan de baja (baja lógica).
/// </summary>
public abstract class Entidad
{
    /// <summary>
    /// ID interno (no se muestra al usuario). Se genera en memoria y es ordenable por fecha,
    /// así la auditoría conoce el ID antes de guardar.
    /// </summary>
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public bool Activo { get; private set; } = true;

    public DateTimeOffset CreadoEn { get; set; }

    public DateTimeOffset? ModificadoEn { get; set; }

    public void DarDeBaja() => Activo = false;

    public void Reactivar() => Activo = true;
}
