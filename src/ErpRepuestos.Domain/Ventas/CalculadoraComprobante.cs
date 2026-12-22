using ErpRepuestos.Domain.Articulos;

namespace ErpRepuestos.Domain.Ventas;

/// <summary>Un renglón tal como lo carga el vendedor: el precio es el que ve en pantalla (con o sin IVA según el comprobante).</summary>
public sealed record RenglonACalcular(decimal Cantidad, decimal PrecioUnitario, decimal Bonificacion, AlicuotaIva AlicuotaIva, decimal ImpuestoInterno = 0);

public sealed record RenglonCalculado(decimal PrecioUnitarioNeto, decimal TotalMostrado, decimal TotalNeto);

public sealed record TotalesComprobante(
    IReadOnlyList<RenglonCalculado> Renglones,
    decimal Subtotal,
    decimal Descuento,
    decimal Neto,
    decimal Iva21,
    decimal Iva105,
    decimal Exento,
    decimal Total,
    decimal ImpuestosInternos = 0);

/// <summary>
/// Calcula los importes de un comprobante. La usan la API al confirmar y la pantalla mientras se carga, así dan lo mismo.
/// <para>
/// Factura A: los precios se cargan sin IVA y el IVA se suma al final (discriminado por alícuota).
/// Factura B y presupuesto: los precios se cargan con IVA (lo que paga el cliente) y el IVA se saca de adentro,
/// así el total es exactamente la suma de lo que se ve, aunque los precios se hayan redondeado a mano.
/// </para>
/// <para>
/// Impuestos internos: un % del artículo sobre su importe sin IVA. Van aparte ("Monto I.I.") y se suman al total;
/// no llevan IVA.
/// </para>
/// </summary>
public static class CalculadoraComprobante
{
    /// <summary>Si los precios del comprobante se ven y se cargan con IVA incluido.</summary>
    public static bool PreciosConIva(Circuito circuito, string letra) => circuito == Circuito.Negro || letra != "A";

    /// <param name="descuentoImporte">Descuento general en pesos (positivo), en lugar del %. Se reparte entre los renglones en proporción a su importe.</param>
    /// <param name="flete">Flete y otras cuentas, como se ven en pantalla (con IVA si los precios van con IVA). Gravado al 21 %; el descuento no lo toca.</param>
    public static TotalesComprobante Calcular(bool preciosConIva, IReadOnlyList<RenglonACalcular> renglones, decimal descuentoPorcentaje, decimal flete = 0, decimal descuentoImporte = 0)
    {
        var calculados = new List<RenglonCalculado>(renglones.Count);
        var mostradoPorAlicuota = new Dictionary<AlicuotaIva, decimal>();
        decimal internos = 0;
        foreach (var r in renglones)
        {
            var tasa = r.AlicuotaIva.Porcentaje() / 100m;
            var total = Redondear(r.Cantidad * r.PrecioUnitario * (1 - r.Bonificacion / 100m));
            var unitarioNeto = preciosConIva ? Math.Round(r.PrecioUnitario / (1 + tasa), 4, MidpointRounding.AwayFromZero) : r.PrecioUnitario;
            var totalNeto = preciosConIva ? Redondear(total / (1 + tasa)) : total;
            calculados.Add(new RenglonCalculado(unitarioNeto, total, totalNeto));
            internos += totalNeto * r.ImpuestoInterno / 100m;
            mostradoPorAlicuota[r.AlicuotaIva] = mostradoPorAlicuota.GetValueOrDefault(r.AlicuotaIva) + total;
        }

        var subtotal = mostradoPorAlicuota.Values.Sum();
        var factorDescuento = 1 - (descuentoImporte == 0 ? descuentoPorcentaje : PorcentajeDe(descuentoImporte, subtotal)) / 100m;
        internos *= factorDescuento;
        var conDescuento = mostradoPorAlicuota.ToDictionary(x => x.Key, x => Redondear(x.Value * factorDescuento));
        if (descuentoImporte != 0 && conDescuento.Count > 0)
        {
            // En pesos tiene que dar justo: el centavo que baila al redondear cada alícuota va a la de mayor importe.
            var mayor = conDescuento.MaxBy(x => Math.Abs(x.Value)).Key;
            conDescuento[mayor] += subtotal - Math.Sign(subtotal) * descuentoImporte - conDescuento.Values.Sum();
        }

        decimal neto21, neto105, exento, iva21, iva105;
        decimal ConDescuento(AlicuotaIva a) => conDescuento.GetValueOrDefault(a);
        if (preciosConIva)
        {
            var bruto21 = ConDescuento(AlicuotaIva.General) + flete;
            var bruto105 = ConDescuento(AlicuotaIva.Reducida);
            exento = ConDescuento(AlicuotaIva.Exento);
            neto21 = Redondear(bruto21 / 1.21m);
            neto105 = Redondear(bruto105 / 1.105m);
            iva21 = bruto21 - neto21;
            iva105 = bruto105 - neto105;
        }
        else
        {
            neto21 = ConDescuento(AlicuotaIva.General) + flete;
            neto105 = ConDescuento(AlicuotaIva.Reducida);
            exento = ConDescuento(AlicuotaIva.Exento);
            iva21 = Redondear(neto21 * 0.21m);
            iva105 = Redondear(neto105 * 0.105m);
        }

        var neto = neto21 + neto105;
        var total2 = neto + iva21 + iva105 + exento;
        var descuento = preciosConIva ? subtotal + flete - total2 : subtotal + flete - (neto + exento);
        return new TotalesComprobante(calculados, subtotal, descuento, neto, iva21, iva105, exento, total2 + Redondear(internos), Redondear(internos));
    }

    /// <summary>Qué % del subtotal es un descuento en pesos. Con 8 decimales, para que al volver a pesos dé el mismo importe.</summary>
    public static decimal PorcentajeDe(decimal descuentoImporte, decimal subtotal) =>
        subtotal == 0 ? 0 : Math.Round(descuentoImporte / Math.Abs(subtotal) * 100m, 8, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Cuánto se descontó de verdad sobre el precio de lista (%), sumando el precio cambiado a mano, la bonificación
    /// y el descuento general. Negativo si se vendió más caro que la lista.
    /// </summary>
    public static decimal DescuentoEfectivo(decimal precioListaNeto, decimal precioUnitarioNeto, decimal bonificacion, decimal descuentoPorcentaje)
    {
        if (precioListaNeto <= 0)
        {
            return 0;
        }

        var final = precioUnitarioNeto * (1 - bonificacion / 100m) * (1 - descuentoPorcentaje / 100m);
        return Math.Round((1 - final / precioListaNeto) * 100m, 2, MidpointRounding.AwayFromZero);
    }

    public static decimal Redondear(decimal importe) => Math.Round(importe, 2, MidpointRounding.AwayFromZero);
}
