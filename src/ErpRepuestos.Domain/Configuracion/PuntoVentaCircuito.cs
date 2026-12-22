using ErpRepuestos.Domain.Comun;
using ErpRepuestos.Domain.Ventas;

namespace ErpRepuestos.Domain.Configuracion;

/// <summary>Con qué punto de venta se numeran los comprobantes nuevos de un circuito.</summary>
public class PuntoVentaCircuito : Entidad
{
    public Circuito Circuito { get; set; }

    public int Numero { get; set; }
}
