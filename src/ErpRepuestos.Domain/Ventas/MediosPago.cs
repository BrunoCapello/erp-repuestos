namespace ErpRepuestos.Domain.Ventas;

public static class MedioPagoExtensiones
{
    public static string Nombre(this MedioPago medio) => medio switch
    {
        MedioPago.Dolares => "Dólares (en pesos)",
        MedioPago.CuentaCorriente => "Cuenta corriente",
        _ => medio.ToString(),
    };
}
