namespace ErpRepuestos.Infrastructure.Seguridad;

/// <summary>Nombres de los claims propios que viajan en el token.</summary>
public static class ClaimsErp
{
    public const string Permiso = Rol.TipoClaimPermiso;
    public const string NombreCompleto = "nombre_completo";

    /// <summary>"true" mientras el usuario no haya cambiado la clave inicial o reseteada.</summary>
    public const string DebeCambiarClave = "debe_cambiar_clave";
}
