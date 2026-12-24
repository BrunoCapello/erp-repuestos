using ErpRepuestos.Domain.Comun;

namespace ErpRepuestos.Domain.Configuracion;

/// <summary>Cuándo y dónde se guardan las copias de la base, y cómo salió la última. Hay una sola.</summary>
public class ConfiguracionBackups : Entidad
{
    /// <summary>Carpeta de la PC donde corre el servidor.</summary>
    public string Carpeta { get; set; } = "";

    /// <summary>Otra copia en un lugar distinto (un pendrive, una carpeta de la nube), por si se rompe la PC.</summary>
    public string? SegundaCarpeta { get; set; }

    public TimeOnly Hora { get; set; } = new(13, 0);

    /// <summary>Las copias más viejas se borran después de hacer una nueva.</summary>
    public int DiasConservar { get; set; } = 30;

    /// <summary>
    /// Con esto se cifra. Sale de la clave que escribe el usuario, que no se guarda en ningún lado: para restaurar hay que saberla.
    /// </summary>
    public byte[] Llave { get; set; } = [];

    public byte[] Sal { get; set; } = [];

    public DateTimeOffset? UltimoIntento { get; set; }

    public DateTimeOffset? UltimoCorrecto { get; set; }

    /// <summary>Qué falló la última vez. Puede haber un backup correcto igual, si lo que falló fue la segunda carpeta.</summary>
    public string? UltimoError { get; set; }

    /// <summary>
    /// Si ya corresponde hacer uno: pasó la hora de hoy (o la de ayer, si la PC estaba apagada) y no hay ninguno desde entonces.
    /// Después de una falla espera <paramref name="espera"/> para volver a probar.
    /// </summary>
    public bool Corresponde(DateTimeOffset ahora, TimeSpan espera)
    {
        if (Llave.Length == 0 || (UltimoError is not null && UltimoIntento + espera > ahora))
        {
            return false;
        }

        var turno = ahora.Date + Hora.ToTimeSpan();
        if (turno > ahora.DateTime)
        {
            turno = turno.AddDays(-1);
        }

        return UltimoCorrecto is not { } ultimo || ultimo.ToOffset(ahora.Offset).DateTime < turno;
    }
}
