using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Clientes;
using ErpRepuestos.Domain.Tesoreria;
using ErpRepuestos.Domain.Ventas;

namespace ErpRepuestos.Infrastructure.Tesoreria;

/// <summary>Controla los medios de pago que llegan de las pantallas y arma los cheques recibidos.</summary>
internal static class LectorPagos
{
    /// <param name="signo">+1 si entra o sale plata; -1 en una devolución.</param>
    /// <param name="retenciones">Solo las cobranzas y los pagos de cuenta corriente las admiten.</param>
    public static (T? Pago, string? Error) Leer<T>(NuevoPagoDto p, int signo, bool retenciones = false)
        where T : LineaPago, new()
    {
        if (!Enum.TryParse<MedioPago>(p.Medio, ignoreCase: false, out var medio) || !Enum.IsDefined(medio))
        {
            return (null, "El medio tiene que ser Efectivo, Dolares, Tarjeta, Transferencia, Cheque o CuentaCorriente.");
        }

        if (medio == MedioPago.Retencion && !retenciones)
        {
            return (null, "Las retenciones se cargan en la cobranza de la cuenta corriente.");
        }

        var importe = p.Importe;
        if (medio == MedioPago.Dolares)
        {
            if (p.MontoDolares is not { } usd || usd == 0 || p.Cotizacion is not > 0)
            {
                return (null, "Para cobrar en dólares cargá el monto en dólares y la cotización.");
            }

            importe = CalculadoraComprobante.Redondear(usd * p.Cotizacion.Value);
        }

        if (importe == 0 || Math.Sign(importe) != signo)
        {
            return (null, signo < 0 ? "En una devolución los importes van en negativo." : "El importe tiene que ser mayor a cero.");
        }

        if (decimal.Round(importe, 2) != importe)
        {
            return (null, "El importe admite hasta 2 decimales.");
        }

        var detalle = Texto(p.Detalle, 100);
        var numero = Texto(p.Numero, 50);
        switch (medio)
        {
            case MedioPago.Tarjeta when detalle is null:
                return (null, "Elegí la tarjeta y el plan.");
            case MedioPago.Tarjeta when numero is null:
                return (null, signo < 0 ? "Cargá el número de cupón de la venta original." : "Cargá el número de cupón del posnet.");
            case MedioPago.Tarjeta when p.Cuotas is < 1 or > 99:
                return (null, "Las cuotas tienen que estar entre 1 y 99.");
            case MedioPago.Transferencia when detalle is null:
                return (null, "Elegí la cuenta donde entró la transferencia.");
            case MedioPago.Cheque when detalle is null || numero is null || p.Fecha is null:
                return (null, "Del cheque cargá el banco, el número y la fecha de cobro.");
            case MedioPago.Retencion when detalle is null || numero is null:
                return (null, "De la retención cargá el impuesto y el número de certificado.");
        }

        return (new T
        {
            Medio = medio,
            Importe = importe,
            Detalle = detalle,
            Numero = numero,
            Cuotas = medio == MedioPago.Tarjeta ? p.Cuotas ?? 1 : null,
            MontoDolares = medio == MedioPago.Dolares ? p.MontoDolares : null,
            Cotizacion = medio == MedioPago.Dolares ? p.Cotizacion : null,
            Fecha = medio is MedioPago.Cheque or MedioPago.Retencion ? p.Fecha : null,
        }, null);
    }

    public static Cheque Cheque(LineaPago pago, DatosChequeDto? datos, Cliente cliente, Circuito circuito, DateOnly ingreso) => new()
    {
        Circuito = circuito,
        Banco = pago.Detalle!,
        Numero = pago.Numero!,
        Importe = pago.Importe,
        FechaIngreso = ingreso,
        FechaCheque = pago.Fecha!.Value,
        FechaClearing = datos?.FechaClearing ?? pago.Fecha.Value.AddDays(2),
        Sucursal = Texto(datos?.Sucursal, 100),
        DelCliente = datos?.DelCliente ?? false,
        Electronico = datos?.Electronico ?? false,
        CodigoElectronico = Texto(datos?.CodigoElectronico, 50),
        NoALaOrden = datos?.NoALaOrden ?? false,
        Cruzado = datos?.Cruzado ?? false,
        Cuit = Texto(datos?.Cuit, 13)?.Replace("-", ""),
        NumeroCuenta = Texto(datos?.NumeroCuenta, 50),
        Titular = Texto(datos?.Titular, 200),
        ClienteId = cliente.Id,
        ClienteCodigo = cliente.Codigo,
        RazonSocial = cliente.RazonSocial,
    };

    /// <summary>Sin espacios de más y cortado al largo; null si está vacío.</summary>
    public static string? Texto(string? t, int largo) =>
        string.IsNullOrWhiteSpace(t) ? null : t.Trim().Length > largo ? t.Trim()[..largo] : t.Trim();
}
