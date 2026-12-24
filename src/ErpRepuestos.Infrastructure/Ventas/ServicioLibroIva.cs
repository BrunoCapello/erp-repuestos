using ErpRepuestos.Infrastructure.Comun;
using System.Globalization;
using System.Text;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Domain.Clientes;
using ErpRepuestos.Domain.Compras;
using ErpRepuestos.Domain.Ventas;
using ErpRepuestos.Infrastructure.Compras;
using ErpRepuestos.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace ErpRepuestos.Infrastructure.Ventas;

/// <summary>
/// Libros IVA de ventas y de compras: los comprobantes del circuito blanco, en orden de fecha, con sus impuestos por separado.
/// Los presupuestos no entran: en modo negro el libro queda vacío.
/// </summary>
public sealed class ServicioLibroIva(ErpDbContext contexto, IModoActual modo, TimeProvider reloj)
{
    public async Task<LibroIvaDto> VentasAsync(FiltroLibroIvaDto filtro, CancellationToken ct = default)
    {
        var (desde, hasta) = Periodo(filtro);
        var consulta = contexto.Comprobantes.AsNoTracking().Visibles(modo.Modo)
            .Where(c => c.Circuito == Circuito.Blanco && !c.Anulado)
            .Where(c => c.Tipo == TipoComprobante.Factura || c.Tipo == TipoComprobante.NotaCredito || c.Tipo == TipoComprobante.NotaDebito)
            .Where(c => c.Fecha >= desde && c.Fecha <= hasta);
        if (Limpio(filtro.Texto) is { } texto)
        {
            var titulares = await contexto.Clientes.IdsPorTextoAsync(texto, ct);
            consulta = consulta.Where(c => titulares.Contains(c.ClienteId));
        }

        if (Enum.TryParse<TipoComprobante>(filtro.Tipo, out var tipo))
        {
            consulta = consulta.Where(c => c.Tipo == tipo);
        }

        if (Limpio(filtro.Letra) is { } letra)
        {
            consulta = consulta.Where(c => c.Letra == letra);
        }

        if (Enum.TryParse<CondicionVenta>(filtro.Condicion, out var condicion))
        {
            consulta = consulta.Where(c => c.CondicionVenta == condicion);
        }

        if (Limpio(filtro.Vendedor) is { } vendedor)
        {
            consulta = consulta.Where(c => c.Vendedor == vendedor);
        }

        if (filtro.DepositoId is { } deposito)
        {
            consulta = consulta.Where(c => c.DepositoId == deposito);
        }

        // Provincia, localidad y zona no se copian al comprobante: son las que el cliente tiene hoy.
        var filas = from c in consulta
                    join cliente in contexto.Clientes on c.ClienteId equals cliente.Id
                    select new { Comprobante = c, cliente.Provincia, cliente.Localidad, cliente.Zona };
        if (Limpio(filtro.Provincia) is { } provincia)
        {
            var parte = Busqueda.Contiene(provincia);
            filas = filas.Where(f => EF.Functions.ILike(f.Provincia!, parte, "\\"));
        }

        if (Limpio(filtro.Localidad) is { } localidad)
        {
            var parte = Busqueda.Contiene(localidad);
            filas = filas.Where(f => EF.Functions.ILike(f.Localidad!, parte, "\\"));
        }

        if (Limpio(filtro.Zona) is { } zona)
        {
            filas = filas.Where(f => f.Zona == zona);
        }

        var datos = await filas
            .OrderBy(f => f.Comprobante.Fecha).ThenBy(f => f.Comprobante.Tipo).ThenBy(f => f.Comprobante.Letra)
            .ThenBy(f => f.Comprobante.PuntoVenta).ThenBy(f => f.Comprobante.Numero)
            .Select(f => new
            {
                f.Comprobante.Id, f.Comprobante.Fecha, f.Comprobante.Tipo, f.Comprobante.Letra, f.Comprobante.PuntoVenta, f.Comprobante.Numero,
                f.Comprobante.ClienteCodigo, f.Comprobante.RazonSocial, f.Comprobante.Cuit, f.Comprobante.CondicionIva, f.Provincia,
                f.Comprobante.Neto, f.Comprobante.Exento, f.Comprobante.Iva21, f.Comprobante.Iva105, f.Comprobante.ImpuestosInternos, f.Comprobante.Total,
                Neto105 = f.Comprobante.Items.Where(i => i.AlicuotaIva == AlicuotaIva.Reducida)
                    .Sum(i => i.TotalNeto * (1 - f.Comprobante.DescuentoPorcentaje / 100m)),
            })
            .ToListAsync(ct);

        var neto105 = datos.Sum(d => CalculadoraComprobante.Redondear(d.Neto105));
        return Armar(
            datos.Select(d => new RenglonLibroIvaDto(d.Id, d.Fecha, d.Tipo.Abreviatura(d.Letra), Numero(d.PuntoVenta, d.Numero),
                d.ClienteCodigo, d.RazonSocial, d.Cuit, Condicion(d.CondicionIva), d.Provincia,
                new ImportesIvaDto(d.Neto, d.Exento, d.Iva21, d.Iva105, 0, d.ImpuestosInternos, 0, 0, 0, d.Total))).ToList(),
            datos.Select(d => d.Tipo.Nombre(Circuito.Blanco) + " " + d.Letra).ToList(),
            [(21m, datos.Sum(d => d.Neto) - neto105, datos.Sum(d => d.Iva21)), (10.5m, neto105, datos.Sum(d => d.Iva105))]);
    }

    /// <summary>
    /// Compras, por fecha imputable (el mes en que se toma el crédito fiscal; si no se cargó, la del comprobante). Lo comprado en
    /// dólares va en pesos a la cotización pactada.
    /// </summary>
    public async Task<LibroIvaDto> ComprasAsync(FiltroLibroIvaDto filtro, CancellationToken ct = default)
    {
        var (desde, hasta) = Periodo(filtro);
        var consulta = contexto.Compras.AsNoTracking().Visibles(modo.Modo)
            .Where(c => c.Circuito == Circuito.Blanco && !c.Anulado && c.Tipo != TipoCompra.OrdenCompra)
            .Where(c => (c.FechaImputable ?? c.Fecha) >= desde && (c.FechaImputable ?? c.Fecha) <= hasta);
        if (Limpio(filtro.Texto) is { } texto)
        {
            var titulares = await contexto.Proveedores.IdsPorTextoAsync(texto, ct);
            consulta = consulta.Where(c => titulares.Contains(c.ProveedorId));
        }

        if (Enum.TryParse<TipoCompra>(filtro.Tipo, out var tipo))
        {
            consulta = consulta.Where(c => c.Tipo == tipo);
        }

        if (Limpio(filtro.Letra) is { } letra)
        {
            consulta = consulta.Where(c => c.Letra == letra);
        }

        if (Enum.TryParse<CondicionVenta>(filtro.Condicion, out var condicion))
        {
            var cuentaCorriente = condicion == CondicionVenta.CuentaCorriente;
            consulta = consulta.Where(c => c.CuentaCorriente == cuentaCorriente);
        }

        if (filtro.DepositoId is { } deposito)
        {
            consulta = consulta.Where(c => c.DepositoId == deposito);
        }

        var filas = from c in consulta
                    join proveedor in contexto.Proveedores on c.ProveedorId equals proveedor.Id
                    select new { Compra = c, proveedor.Provincia, proveedor.Localidad };
        if (Limpio(filtro.Provincia) is { } provincia)
        {
            var parte = Busqueda.Contiene(provincia);
            filas = filas.Where(f => EF.Functions.ILike(f.Provincia!, parte, "\\"));
        }

        if (Limpio(filtro.Localidad) is { } localidad)
        {
            var parte = Busqueda.Contiene(localidad);
            filas = filas.Where(f => EF.Functions.ILike(f.Localidad!, parte, "\\"));
        }

        var datos = await filas
            .OrderBy(f => f.Compra.FechaImputable ?? f.Compra.Fecha).ThenBy(f => f.Compra.RazonSocial).ThenBy(f => f.Compra.Numero)
            .Select(f => new
            {
                f.Compra,
                f.Provincia,
                Items = f.Compra.Items.Select(i => new { i.Cantidad, i.PrecioUnitario, i.Bonificacion, i.PorcentajeIva, i.ArticuloId, i.Descripcion }).ToList(),
            })
            .ToListAsync(ct);

        var gastos = new List<GastoIvaDto>();
        var renglones = new List<RenglonLibroIvaDto>(datos.Count);
        var alicuotas = new List<(decimal Porcentaje, decimal Neto, decimal Iva)>();
        foreach (var d in datos)
        {
            var c = d.Compra;
            decimal Pesos(decimal importe) => CalculadoraComprobante.Redondear(importe * c.Cambio);
            var calculo = CalculadoraCompra.Calcular(CalculadoraCompra.DiscriminaIva(c.Circuito, c.Letra),
                d.Items.Select(i => new RenglonCompra(i.Cantidad, i.PrecioUnitario, i.Bonificacion, i.PorcentajeIva)).ToList(), c.DescuentoPorcentaje);
            var porAlicuota = calculo.Alicuotas.Select(a => (a.Porcentaje, Neto: Pesos(a.Neto), Iva: Pesos(a.Iva))).ToList();
            alicuotas.AddRange(porAlicuota);
            decimal Iva(decimal porcentaje) => porAlicuota.Where(a => a.Porcentaje == porcentaje).Sum(a => a.Iva);

            // "Otros" sale por diferencia: así el centavo que se pierde al pasar de dólares a pesos no descuadra el renglón.
            var sinOtros = new ImportesIvaDto(porAlicuota.Sum(a => a.Neto), Pesos(c.Exento), Iva(21m), Iva(10.5m), Iva(27m),
                Pesos(c.ImpuestosInternos), Pesos(c.PercepcionIva), Pesos(c.PercepcionIibb), 0, Pesos(c.Total));
            var otros = sinOtros.Total - sinOtros.Neto - sinOtros.Exento - sinOtros.Iva - sinOtros.ImpuestosInternos - sinOtros.PercepcionIva - sinOtros.PercepcionIibb;
            renglones.Add(new RenglonLibroIvaDto(c.Id, c.FechaImputable ?? c.Fecha, c.Tipo.Abreviatura(c.Letra), Numero(c.PuntoVenta, c.Numero),
                c.ProveedorCodigo, c.RazonSocial, c.Cuit, Condicion(c.CondicionIva), d.Provincia, sinOtros with { Otros = otros }));
            foreach (var i in d.Items.Where(i => i.ArticuloId is null))
            {
                gastos.Add(new GastoIvaDto(c.FechaImputable ?? c.Fecha, c.Tipo.Abreviatura(c.Letra), Numero(c.PuntoVenta, c.Numero), c.RazonSocial,
                    Provincia(d.Provincia), c.CuentaContable, i.Descripcion,
                    Pesos(i.Cantidad * i.PrecioUnitario * (1 - i.Bonificacion / 100m) * (1 - c.DescuentoPorcentaje / 100m))));
            }
        }

        return Armar(renglones, datos.Select(d => d.Compra.Tipo.Nombre().Replace(" de proveedor", "") + " " + d.Compra.Letra).ToList(), alicuotas, gastos);
    }

    /// <summary>Sin fechas, el mes en curso.</summary>
    private (DateOnly Desde, DateOnly Hasta) Periodo(FiltroLibroIvaDto filtro)
    {
        var hoy = DateOnly.FromDateTime(reloj.GetLocalNow().DateTime);
        return (filtro.Desde ?? new DateOnly(hoy.Year, hoy.Month, 1), filtro.Hasta ?? hoy);
    }

    private static LibroIvaDto Armar(IReadOnlyList<RenglonLibroIvaDto> renglones, IReadOnlyList<string> nombres,
        IReadOnlyList<(decimal Porcentaje, decimal Neto, decimal Iva)> alicuotas, IReadOnlyList<GastoIvaDto>? gastos = null)
    {
        var totales = renglones.Aggregate(ImportesIvaDto.Cero, (suma, r) => suma + r.Importes);
        var porAlicuota = alicuotas.GroupBy(a => a.Porcentaje).OrderByDescending(g => g.Key)
            .Select(g => new ResumenIvaDto("IVA " + g.Key.ToString("0.#", CultureInfo.InvariantCulture).Replace('.', ',') + " %", null, g.Sum(a => a.Neto), g.Sum(a => a.Iva), g.Sum(a => a.Neto + a.Iva)))
            .Where(r => r.Neto != 0 || r.Iva != 0).ToList();
        if (totales.Exento != 0)
        {
            porAlicuota.Add(new ResumenIvaDto("Exento o sin discriminar", null, totales.Exento, 0, totales.Exento));
        }

        var porComprobante = renglones.Zip(nombres).GroupBy(x => x.Second).OrderBy(g => g.Key)
            .Select(g => new ResumenIvaDto(g.Key, g.Count(), g.Sum(x => x.First.Importes.Neto + x.First.Importes.Exento),
                g.Sum(x => x.First.Importes.Iva), g.Sum(x => x.First.Importes.Total)))
            .ToList();
        // La mercadería sale por diferencia: así mercadería más gastos da siempre el neto del libro.
        var gastosPorProvincia = (gastos ?? []).GroupBy(g => Clave(g.Provincia)).ToDictionary(g => g.Key, g => g.Sum(x => x.Neto));
        var porProvincia = renglones.GroupBy(r => Clave(Provincia(r.Provincia)))
            .Select(g =>
            {
                var suma = g.Aggregate(ImportesIvaDto.Cero, (s, r) => s + r.Importes);
                var deGastos = gastosPorProvincia.GetValueOrDefault(g.Key);
                return new ProvinciaIvaDto(Provincia(g.First().Provincia), g.Count(), suma.Neto + suma.Exento - deGastos, deGastos, suma.Iva, suma.PercepcionIibb, suma.Total);
            })
            .OrderBy(p => p.Provincia, StringComparer.CurrentCultureIgnoreCase).ToList();
        return new LibroIvaDto(renglones, totales, porAlicuota, porComprobante, porProvincia, gastos ?? []);
    }

    private static string Provincia(string? provincia) => Limpio(provincia) ?? "Sin provincia";

    /// <summary>"Córdoba", "CORDOBA" y "cordoba" son la misma.</summary>
    private static string Clave(string provincia) => string.Concat(provincia.Normalize(NormalizationForm.FormD)
        .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)).ToUpperInvariant();

    private static string Numero(int puntoVenta, long numero) => $"{puntoVenta:0000}-{numero:00000000}";

    private static string? Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    private static string Condicion(CondicionIva condicion) => condicion switch
    {
        CondicionIva.ResponsableInscripto => "Resp. inscripto",
        CondicionIva.ConsumidorFinal => "Cons. final",
        _ => condicion.ToString(),
    };
}
