using ErpRepuestos.Domain.Ventas;

namespace ErpRepuestos.Infrastructure.Ventas;

/// <summary>Configuración de ventas (sección "Erp:Ventas" de appsettings).</summary>
public sealed class OpcionesVentas
{
    public const string Seccion = "Erp:Ventas";

    /// <summary>Punto de venta de las facturas (el habilitado en ARCA), mientras no se cargue en Configuración → Puntos de venta.</summary>
    public int PuntoVentaBlanco { get; set; } = 1;

    /// <summary>Punto de venta interno de los presupuestos. No va a ARCA: solo separa la numeración.</summary>
    public int PuntoVentaNegro { get; set; } = 2;

    /// <summary>Días que tiene el cliente para pagar una factura de cuenta corriente si no se carga el vencimiento.</summary>
    public int DiasVencimiento { get; set; } = 30;

    public int PuntoVenta(Circuito circuito) => circuito == Circuito.Negro ? PuntoVentaNegro : PuntoVentaBlanco;
}

/// <summary>El modo en que está trabajando el usuario de la petición (lo cambia Ctrl+2).</summary>
public interface IModoActual
{
    ModoTrabajo Modo { get; }
}

/// <summary>Para procesos sin usuario y para pruebas.</summary>
public sealed class ModoFijo(ModoTrabajo modo = ModoTrabajo.Blanco) : IModoActual
{
    public ModoTrabajo Modo { get; } = modo;
}
