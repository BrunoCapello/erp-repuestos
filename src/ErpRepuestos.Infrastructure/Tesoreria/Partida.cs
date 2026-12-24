using System.Globalization;
using ErpRepuestos.Contratos.Tesoreria;

namespace ErpRepuestos.Infrastructure.Tesoreria;

/// <summary>Algo que se debe (o un crédito, en negativo) en la cuenta de un cliente o de un proveedor.</summary>
internal sealed record Partida(string Origen, Guid Id, Guid TitularId, string Tipo, string Nombre, string Numero, DateOnly Fecha, DateOnly? Vencimiento,
    decimal Total, decimal Pagado, string? Clase = null)
{
    public const string DeComprobante = "Comprobante";

    /// <summary>Lo que quedó a cuenta de un recibo o de un pago.</summary>
    public const string DeRecibo = "Recibo";

    public const string DeCheque = "Cheque";
    public const string DeChequePropio = "ChequePropio";

    /// <summary>Lo que quedó pendiente en el sistema anterior.</summary>
    public const string DeSaldoInicial = "SaldoInicial";

    public decimal Deuda => Total - Pagado;

    public PartidaDto ADto(DateOnly hoy) => new(Origen, Id, Tipo, Nombre, Numero, Fecha, Vencimiento, Total, Pagado, Deuda,
        Vencimiento is { } v ? hoy.DayNumber - v.DayNumber : null, Clase);
}

/// <summary>Un movimiento de la cuenta. Positivo: sube lo que se debe.</summary>
internal sealed record MovimientoCuenta(DateOnly Fecha, DateTimeOffset RegistradoEn, string Movimiento, string Comprobante, decimal Importe,
    string Moneda = "Pesos", decimal? Cotizacion = null)
{
    /// <summary>Lo que solo tiene fecha va al principio del día.</summary>
    public static DateTimeOffset Comienzo(DateOnly dia) => new(dia.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
}

/// <summary>Lo que es igual en las cuentas de clientes y en las de proveedores.</summary>
internal static class Cuentas
{
    public const decimal Tolerancia = 0.01m;
    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-AR");

    public static string Pesos(decimal importe) => importe.ToString("C2", Cultura);

    /// <summary>Promedio de días al vencimiento, pesado por la deuda. Negativo: vencido.</summary>
    public static decimal? DiasPonderados(IEnumerable<Partida> partidas, DateOnly hoy)
    {
        var conVencimiento = partidas.Where(p => p.Deuda > 0 && p.Vencimiento is not null).ToList();
        var peso = conVencimiento.Sum(p => p.Deuda);
        return peso == 0 ? null : Math.Round(conVencimiento.Sum(p => p.Deuda * (p.Vencimiento!.Value.DayNumber - hoy.DayNumber)) / peso, 2);
    }

    /// <summary>Controla lo que se paga de cada partida. La misma partida no puede venir dos veces.</summary>
    public static (List<(Partida Partida, decimal Importe, decimal Descuento)> Aplicaciones, string? Error) LeerAplicaciones(
        IReadOnlyList<AplicacionDto>? pedidas, IEnumerable<Partida> partidas)
    {
        var libres = partidas.ToDictionary(p => (p.Origen, p.Id));
        var leidas = new List<(Partida, decimal, decimal)>();
        foreach (var a in (pedidas ?? []).Where(a => a.Importe != 0 || a.Descuento != 0))
        {
            if (!libres.Remove((a.Origen, a.Id), out var p) || p.Deuda == 0)
            {
                return ([], "Uno de los comprobantes ya está pago o no es de esta cuenta. Actualizá la cuenta.");
            }

            if (decimal.Round(a.Importe, 2) != a.Importe || decimal.Round(a.Descuento, 2) != a.Descuento)
            {
                return ([], $"{p.Numero}: los importes admiten hasta 2 decimales.");
            }

            if (a.Descuento < 0 || (a.Descuento > 0 && p.Deuda < 0))
            {
                return ([], $"{p.Numero}: el descuento va en positivo y solo sobre lo que se debe.");
            }

            if (a.Importe != 0 && Math.Sign(a.Importe) != Math.Sign(p.Deuda))
            {
                return ([], p.Deuda < 0 ? $"{p.Numero} es un crédito a favor: va en negativo." : $"{p.Numero}: el pago tiene que ser mayor a cero.");
            }

            if (Math.Abs(a.Importe + a.Descuento) > Math.Abs(p.Deuda) + Tolerancia)
            {
                return ([], $"{p.Numero}: se paga {Pesos(a.Importe + a.Descuento)} y se debe {Pesos(p.Deuda)}.");
            }

            leidas.Add((p, a.Importe, a.Descuento));
        }

        return (leidas, null);
    }

    /// <summary>Lo que entra (o sale) tiene que alcanzar para lo aplicado; lo que sobra queda a cuenta.</summary>
    public static string? ControlarTotal(decimal total, decimal aplicado, bool hayAplicaciones)
    {
        if (!hayAplicaciones && total == 0)
        {
            return "Cargá cuánto se paga de cada comprobante, o un pago a cuenta.";
        }

        return aplicado < -Tolerancia ? "Los créditos usados superan lo que se paga."
            : aplicado > total + Tolerancia ? $"Lo cargado ({Pesos(total)}) no alcanza para lo que se paga ({Pesos(aplicado)}). Faltan {Pesos(aplicado - total)}."
            : null;
    }

    /// <param name="alHaber">En la cuenta de un proveedor lo que se le debe va al haber; en la de un cliente, al debe.</param>
    public static MovimientosCuentaDto Movimientos(IEnumerable<MovimientoCuenta> todos, DateOnly? desde, DateOnly? hasta, bool alHaber = false)
    {
        var ordenados = todos.OrderBy(m => m.Fecha).ThenBy(m => m.RegistradoEn).ToList();
        var inicial = ordenados.Where(m => m.Fecha < desde).Sum(m => m.Importe);
        var saldo = inicial;
        var filas = new List<MovimientoCuentaDto>();
        foreach (var m in ordenados.Where(m => (desde is null || m.Fecha >= desde) && (hasta is null || m.Fecha <= hasta)))
        {
            saldo += m.Importe;
            var debe = alHaber ? -m.Importe : m.Importe;
            filas.Add(new MovimientoCuentaDto(m.Fecha, m.RegistradoEn, m.Movimiento, m.Comprobante, m.Moneda, m.Cotizacion, Math.Max(debe, 0), Math.Max(-debe, 0), saldo));
        }

        return new MovimientosCuentaDto(inicial, filas, filas.Sum(f => f.Debe), filas.Sum(f => f.Haber), saldo);
    }

    /// <summary>La deuda de un titular por cuánto hace que venció.</summary>
    public static DeudaDto Deuda(IReadOnlyCollection<Partida> partidas, DateOnly hoy, Guid id, string codigo, string razonSocial, string? telefono, string? vendedor,
        DateOnly? ultimoPago)
    {
        int Dias(Partida p) => hoy.DayNumber - (p.Vencimiento ?? p.Fecha).DayNumber;
        decimal Tramo(int desde, int hasta) => partidas.Where(p => p.Deuda > 0 && Dias(p) >= desde && Dias(p) <= hasta).Sum(p => p.Deuda);
        return new DeudaDto(id, codigo, razonSocial, telefono, vendedor, Tramo(int.MinValue, 0), Tramo(1, 30), Tramo(31, 60), Tramo(61, 90), Tramo(91, int.MaxValue),
            partidas.Where(p => p.Deuda < 0).Sum(p => p.Deuda), partidas.Sum(p => p.Deuda), ultimoPago, Tramo(-7, 0));
    }

    public static bool TieneVencido(this DeudaDto d) => d.Hasta30 + d.Hasta60 + d.Hasta90 + d.Mas90 > 0;
}
