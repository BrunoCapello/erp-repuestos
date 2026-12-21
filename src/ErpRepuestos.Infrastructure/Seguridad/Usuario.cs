using Microsoft.AspNetCore.Identity;

namespace ErpRepuestos.Infrastructure.Seguridad;

/// <summary>Persona que entra al sistema. Siempre con nombre propio, nunca un usuario genérico.</summary>
public class Usuario : IdentityUser<Guid>
{
    public Usuario() => Id = Guid.CreateVersion7();

    public required string NombreCompleto { get; set; }

    public bool Activo { get; set; } = true;

    /// <summary>En el primer ingreso o después de un reseteo, el sistema obliga a cambiar la clave.</summary>
    public bool DebeCambiarClave { get; set; } = true;

    /// <summary>Tope de descuento que puede aplicar en una venta (porcentaje). Null = sin tope.</summary>
    public decimal? TopeDescuento { get; set; }

    /// <summary>
    /// Porcentaje de comisión sobre lo que vende. Null = no cobra comisión (así quedan todos al crearse).
    /// Se liquida cuando estén las ventas; mientras nadie la tenga cargada, el tema no aparece en ningún lado.
    /// </summary>
    public decimal? Comision { get; set; }
}
