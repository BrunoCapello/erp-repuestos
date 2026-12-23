using ErpRepuestos.Domain.Comun;
using ErpRepuestos.Domain.Configuracion;

namespace ErpRepuestos.Domain.Tesoreria;

/// <summary>Una sucursal de un banco. El número no se repite dentro del banco; el nombre sí puede (dos "Centro").</summary>
public class SucursalBanco : Entidad
{
    /// <summary>El banco, de la tabla auxiliar de bancos.</summary>
    public Guid BancoId { get; set; }

    public ItemTabla? Banco { get; set; }

    /// <summary>3 cifras.</summary>
    public required string Codigo { get; set; }

    public required string Nombre { get; set; }

    public string? Direccion { get; set; }

    public string? Telefono { get; set; }
}
