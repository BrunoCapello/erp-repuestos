using ErpRepuestos.Domain.Comun;

namespace ErpRepuestos.Domain.Inventario;

/// <summary>Lugar físico donde se guarda stock. Hoy hay uno solo, pero el sistema admite varios.</summary>
public class Deposito : Entidad
{
    public required string Nombre { get; set; }

    public string? Direccion { get; set; }

    /// <summary>El que se propone en ventas y compras. Hay uno solo.</summary>
    public bool Principal { get; set; }
}
