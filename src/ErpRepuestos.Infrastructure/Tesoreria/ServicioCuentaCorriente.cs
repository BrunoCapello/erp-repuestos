using ErpRepuestos.Contratos.Tesoreria;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Clientes;
using ErpRepuestos.Domain.Tesoreria;
using ErpRepuestos.Domain.Ventas;
using ErpRepuestos.Infrastructure.Auditoria;
using ErpRepuestos.Infrastructure.Comun;
using ErpRepuestos.Infrastructure.Persistencia;
using ErpRepuestos.Infrastructure.Ventas;
using Microsoft.EntityFrameworkCore;

namespace ErpRepuestos.Infrastructure.Tesoreria;

/// <summary>
/// Cuenta corriente de clientes: qué debe cada uno, los movimientos y la cobranza. Cada circuito tiene su cuenta;
/// en gris se ven las dos juntas pero no se cobra.
/// </summary>
public sealed class ServicioCuentaCorriente(
    ErpDbContext contexto, IUsuarioActual usuario, IModoActual modoActual, OpcionesVentas opciones, TimeProvider reloj)
{
    private DateOnly Hoy => DateOnly.FromDateTime(reloj.GetLocalNow().DateTime);

    private ModoTrabajo Modo => modoActual.Modo;

    /// <param name="todas">También lo ya saldado.</param>
    public async Task<CuentaCorrienteDto?> ObtenerAsync(Guid clienteId, bool remitos = false, bool todas = false, CancellationToken ct = default)
    {
        var cliente = await contexto.Clientes.AsNoTracking().FirstOrDefaultAsync(c => c.Id == clienteId, ct);
        if (cliente is null)
        {
            return null;
        }

        var partidas = await PartidasAsync([clienteId], ct);
        var visibles = partidas.Where(p => todas || p.Deuda != 0).Select(p => p.ADto(Hoy)).ToList();
        if (remitos)
        {
            visibles.AddRange(await RemitosAsync(clienteId, ct));
        }

        var cheques = await contexto.Cheques.AsNoTracking().Visibles(Modo).SinCobrar(Hoy).Where(c => c.ClienteId == clienteId)
            .OrderBy(c => c.FechaCheque)
            .Select(c => new ChequeCuentaDto(c.Id, c.Banco, c.Numero, c.FechaIngreso, c.FechaCheque, c.Importe, c.Estado.ToString()))
            .ToListAsync(ct);
        var comprobantes = partidas.Sum(p => p.Deuda);
        var totalCheques = cheques.Sum(c => c.Importe);
        var sinFacturar = await contexto.SinFacturarAsync(clienteId, Modo, ct);
        return new CuentaCorrienteDto(cliente.Id, cliente.Codigo, cliente.RazonSocial, cliente.Cuit, cliente.Telefono, cliente.CuentaCorriente,
            visibles.OrderBy(p => p.Fecha).ThenBy(p => p.Numero).ToList(), cheques, comprobantes, totalCheques, comprobantes + totalCheques,
            cliente.LimiteCredito, cliente.LimiteCredito - comprobantes - totalCheques - sinFacturar,
            Cuentas.DiasPonderados(partidas, Hoy), sinFacturar);
    }

    /// <summary>Debe, haber y saldo, del más viejo al más nuevo.</summary>
    public async Task<MovimientosCuentaDto> MovimientosAsync(Guid clienteId, DateOnly? desde, DateOnly? hasta, CancellationToken ct = default)
    {
        var comprobantes = await contexto.Comprobantes.AsNoTracking().Visibles(Modo)
            .Where(c => c.ClienteId == clienteId && c.ImporteCuentaCorriente != 0)
            .Select(c => new { c.Fecha, c.RegistradoEn, c.Tipo, c.Circuito, c.Letra, c.PuntoVenta, c.Numero, c.Moneda, c.Cotizacion, Importe = c.ImporteCuentaCorriente })
            .ToListAsync(ct);
        var recibos = await contexto.Recibos.AsNoTracking().Visibles(Modo).Where(r => r.ClienteId == clienteId && !r.Anulado)
            .Select(r => new { r.Fecha, r.RegistradoEn, r.PuntoVenta, r.Numero, r.Total, r.Descuento })
            .ToListAsync(ct);
        var rechazados = await contexto.Cheques.AsNoTracking().Visibles(Modo).Where(c => c.ClienteId == clienteId && c.Estado == EstadoCheque.Rechazado)
            .Select(c => new { Fecha = c.FechaRechazo!.Value, c.Banco, c.Numero, c.Importe })
            .ToListAsync(ct);

        var iniciales = await contexto.SaldosIniciales.AsNoTracking().Visibles(Modo).Where(s => s.ClienteId == clienteId).ToListAsync(ct);

        return Cuentas.Movimientos(
            comprobantes.Select(c => new MovimientoCuenta(c.Fecha, c.RegistradoEn, c.Tipo.Nombre(c.Circuito),
                    Comprobante.FormatoNumero(c.Tipo, c.Letra, c.PuntoVenta, c.Numero), c.Importe, c.Moneda.ToString(), c.Cotizacion))
                .Concat(recibos.Where(r => r.Total != 0).Select(r => new MovimientoCuenta(r.Fecha, r.RegistradoEn, "Recibo", Recibo.FormatoNumero(r.PuntoVenta, r.Numero), -r.Total)))
                .Concat(recibos.Where(r => r.Descuento != 0).Select(r => new MovimientoCuenta(r.Fecha, r.RegistradoEn, "Descuento por pago", Recibo.FormatoNumero(r.PuntoVenta, r.Numero), -r.Descuento)))
                .Concat(rechazados.Select(c => new MovimientoCuenta(c.Fecha, MovimientoCuenta.Comienzo(c.Fecha), "Cheque rechazado", $"{c.Banco} {c.Numero}", c.Importe)))
                .Concat(iniciales.Select(ExtensionesTesoreria.Movimiento)),
            desde, hasta);
    }

    /// <summary>Todos los clientes con saldo, por antigüedad.</summary>
    /// <param name="texto">Código, CUIT o palabras del nombre.</param>
    public async Task<IReadOnlyList<DeudaDto>> DeudasAsync(string? texto, string? vendedor, bool soloVencidas, CancellationToken ct = default)
    {
        var clientes = await contexto.Clientes.AsNoTracking().FiltrarPorTextoAsync(texto, ct);

        if (!string.IsNullOrWhiteSpace(vendedor))
        {
            clientes = clientes.Where(c => c.Vendedor == vendedor);
        }

        var datos = await clientes.Select(c => new { c.Id, c.Codigo, c.RazonSocial, c.Telefono, c.Vendedor }).ToDictionaryAsync(c => c.Id, ct);
        var filtra = !string.IsNullOrWhiteSpace(texto) || !string.IsNullOrWhiteSpace(vendedor);
        var partidas = await PartidasAsync(filtra ? datos.Keys.ToList() : null, ct);
        var cobros = await contexto.Recibos.AsNoTracking().Visibles(Modo).Where(r => !r.Anulado && r.Total > 0)
            .GroupBy(r => r.ClienteId).Select(g => new { g.Key, Fecha = g.Max(r => r.Fecha) }).ToDictionaryAsync(g => g.Key, g => g.Fecha, ct);
        return partidas.Where(p => p.Deuda != 0).GroupBy(p => p.TitularId)
            .Select(g => Cuentas.Deuda(g.ToList(), Hoy, g.Key, datos[g.Key].Codigo, datos[g.Key].RazonSocial, datos[g.Key].Telefono, datos[g.Key].Vendedor,
                cobros.TryGetValue(g.Key, out var fecha) ? fecha : null))
            .Where(d => !soloVencidas || d.TieneVencido())
            .OrderByDescending(d => d.Saldo).ToList();
    }

    public async Task<Resultado<ReciboDto>> CobrarAsync(NuevoReciboDto pedido, CancellationToken ct = default)
    {
        if (Modo == ModoTrabajo.Gris)
        {
            return Invalido("modo", "En modo gris no se cobra: solo se consulta.");
        }

        var circuito = Modo == ModoTrabajo.Negro ? Circuito.Negro : Circuito.Blanco;
        var fecha = pedido.Fecha ?? Hoy;
        if (fecha > Hoy)
        {
            return Invalido("fecha", "La fecha del cobro no puede ser futura.");
        }

        if (pedido.Observaciones?.Length > 1000)
        {
            return Invalido("observaciones", "Las observaciones admiten hasta 1000 caracteres.");
        }

        var pagos = new List<PagoRecibo>();
        for (var n = 0; n < (pedido.Pagos?.Count ?? 0); n++)
        {
            var (pago, error) = LectorPagos.Leer<PagoRecibo>(pedido.Pagos![n], 1, retenciones: true);
            if (error is null && pago!.Medio == MedioPago.CuentaCorriente)
            {
                error = "Una cobranza no se puede pagar con cuenta corriente.";
            }

            if (error is not null)
            {
                return Invalido($"pagos[{n}]", error);
            }

            pagos.Add(pago!);
        }

        await using var transaccion = await contexto.Database.BeginTransactionAsync(ct);

        // El cliente queda bloqueado hasta el final: dos cobranzas a la vez no pagan dos veces lo mismo.
        var cliente = await contexto.Clientes.FromSqlInterpolated($"SELECT * FROM clientes WHERE id = {pedido.TitularId} FOR UPDATE")
            .AsNoTracking().FirstOrDefaultAsync(ct);
        if (cliente is null)
        {
            return Invalido("clienteId", "Elegí el cliente.");
        }

        var (leidas, malaAplicacion) = Cuentas.LeerAplicaciones(pedido.Aplicaciones, await PartidasAsync([cliente.Id], ct));
        if (malaAplicacion is not null)
        {
            return Invalido("aplicaciones", malaAplicacion);
        }

        var aplicaciones = leidas.Select(a => new AplicacionRecibo
        {
            ComprobanteId = a.Partida.Origen == Partida.DeComprobante ? a.Partida.Id : null,
            ReciboOrigenId = a.Partida.Origen == Partida.DeRecibo ? a.Partida.Id : null,
            ChequeId = a.Partida.Origen == Partida.DeCheque ? a.Partida.Id : null,
            SaldoInicialId = a.Partida.Origen == Partida.DeSaldoInicial ? a.Partida.Id : null,
            Importe = a.Importe,
            Descuento = a.Descuento,
        }).ToList();
        await contexto.AsignarCuentasAsync(pagos, ct);
        var total = pagos.Sum(p => p.Importe);
        var aplicado = aplicaciones.Sum(a => a.Importe);
        if (Cuentas.ControlarTotal(total, aplicado, aplicaciones.Count > 0) is { } falta)
        {
            return Invalido("pagos", falta);
        }

        var recibo = new Recibo
        {
            Circuito = circuito,
            PuntoVenta = await contexto.PuntoVentaAsync(opciones, circuito, ct),
            Fecha = fecha,
            RegistradoEn = reloj.GetUtcNow(),
            Usuario = usuario.Nombre,
            Cobrador = LectorPagos.Texto(pedido.Cobrador, 100),
            ClienteId = cliente.Id,
            ClienteCodigo = cliente.Codigo,
            RazonSocial = cliente.RazonSocial,
            Cuit = cliente.Cuit,
            Total = total,
            Descuento = aplicaciones.Sum(a => a.Descuento),
            ACuenta = total - aplicado,
            Observaciones = LectorPagos.Texto(pedido.Observaciones, 1000),
            Aplicaciones = aplicaciones,
            Pagos = pagos,
        };
        recibo.Numero = await contexto.TomarNumeroAsync(circuito, Numeracion.Recibo, "X", recibo.PuntoVenta, ct);
        contexto.Recibos.Add(recibo);
        foreach (var (pago, dato) in pagos.Zip(pedido.Pagos!))
        {
            if (pago.Medio == MedioPago.Cheque)
            {
                var cheque = LectorPagos.Cheque(pago, dato.Cheque, cliente, circuito, fecha);
                cheque.ReciboId = recibo.Id;
                await contexto.NumerarAsync(cheque, ct);
                contexto.Cheques.Add(cheque);
            }
        }

        await contexto.SaveChangesAsync(ct);
        await transaccion.CommitAsync(ct);
        contexto.ChangeTracker.Clear();
        return Resultado<ReciboDto>.Ok((await ObtenerReciboAsync(recibo.Id, ct))!);
    }

    /// <summary>La deuda vuelve a como estaba antes del recibo y sus cheques salen de la cartera.</summary>
    public async Task<Resultado<ReciboDto>> AnularReciboAsync(Guid id, string? motivo, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(motivo))
        {
            return Invalido("motivo", "Cargá el motivo de la anulación.");
        }

        await using var transaccion = await contexto.Database.BeginTransactionAsync(ct);
        var recibo = await contexto.Recibos.Visibles(Modo).FirstOrDefaultAsync(r => r.Id == id, ct);
        if (recibo is null)
        {
            return Resultado<ReciboDto>.NoEncontrado();
        }

        await contexto.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM clientes WHERE id = {recibo.ClienteId} FOR UPDATE", ct);
        await contexto.Entry(recibo).ReloadAsync(ct);
        if (Modo == ModoTrabajo.Gris)
        {
            return Invalido("modo", "En modo gris no se anula: solo se consulta.");
        }

        if (recibo.Anulado)
        {
            return Invalido("id", "El recibo ya está anulado.");
        }

        if (await contexto.AplicacionesRecibo.AnyAsync(a => a.ReciboOrigenId == id && !a.Recibo!.Anulado, ct))
        {
            return Invalido("id", "Lo que quedó a cuenta de este recibo ya se usó en otro: anulá primero el otro.");
        }

        var cheques = await contexto.Cheques.Where(c => c.ReciboId == id).ToListAsync(ct);
        if (cheques.FirstOrDefault(c => c.Estado != EstadoCheque.EnCartera) is { } usado)
        {
            return Invalido("id", $"El cheque {usado.Numero} de {usado.Banco} ya no está en cartera: no se puede anular el recibo.");
        }

        foreach (var cheque in cheques)
        {
            cheque.Estado = EstadoCheque.Anulado;
        }

        recibo.Anulado = true;
        recibo.MotivoAnulacion = LectorPagos.Texto(motivo, 300);
        recibo.AnuladoPor = usuario.Nombre;
        recibo.AnuladoEn = reloj.GetUtcNow();
        await contexto.SaveChangesAsync(ct);
        await transaccion.CommitAsync(ct);
        contexto.ChangeTracker.Clear();
        return Resultado<ReciboDto>.Ok((await ObtenerReciboAsync(id, ct))!);
    }

    public async Task<ReciboDto?> ObtenerReciboAsync(Guid id, CancellationToken ct = default)
    {
        var r = await contexto.Recibos.AsNoTracking().Visibles(Modo).Include(x => x.Pagos).Include(x => x.Aplicaciones).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (r is null)
        {
            return null;
        }

        var idsComprobantes = r.Aplicaciones.Select(a => a.ComprobanteId).OfType<Guid>().ToList();
        var idsRecibos = r.Aplicaciones.Select(a => a.ReciboOrigenId).OfType<Guid>().ToList();
        var idsCheques = r.Aplicaciones.Select(a => a.ChequeId).OfType<Guid>().ToList();
        var nombres = (await contexto.Comprobantes.AsNoTracking().Where(c => idsComprobantes.Contains(c.Id)).ToListAsync(ct))
            .ToDictionary(c => c.Id, c => (Nombre: c.NumeroCompleto, Total: c.ImporteCuentaCorriente));
        foreach (var x in await contexto.Recibos.AsNoTracking().Where(x => idsRecibos.Contains(x.Id)).ToListAsync(ct))
        {
            nombres[x.Id] = ($"{x.NumeroCompleto} (a cuenta)", -x.ACuenta);
        }

        foreach (var c in await contexto.Cheques.AsNoTracking().Where(c => idsCheques.Contains(c.Id)).ToListAsync(ct))
        {
            nombres[c.Id] = ($"Cheque rechazado {c.Banco} {c.Numero}", c.Importe);
        }

        var idsIniciales = r.Aplicaciones.Select(a => a.SaldoInicialId).OfType<Guid>().ToList();
        foreach (var s in await contexto.SaldosIniciales.AsNoTracking().Where(s => idsIniciales.Contains(s.Id)).ToListAsync(ct))
        {
            nombres[s.Id] = ($"{s.Tipo} {s.Numero} (saldo inicial)", s.Importe);
        }

        return new ReciboDto(r.Id, r.NumeroCompleto, r.Fecha, r.RegistradoEn, r.Usuario, r.Cobrador, r.ClienteId, r.ClienteCodigo, r.RazonSocial, r.Cuit,
            r.Total, r.Descuento, r.ACuenta, r.Observaciones, r.Anulado, r.MotivoAnulacion, r.AnuladoPor, r.AnuladoEn,
            r.Aplicaciones.OrderBy(a => a.Id).Select(a =>
            {
                var (nombre, total) = nombres[(a.ComprobanteId ?? a.ReciboOrigenId ?? a.ChequeId ?? a.SaldoInicialId)!.Value];
                return new AplicacionReciboDto(nombre, a.Importe, a.Descuento, total);
            }).ToList(),
            r.Pagos.OrderBy(p => p.Id).Select(p => new PagoComprobanteDto(p.Medio.ToString(), p.Importe, p.Detalle, p.Numero, p.Cuotas, p.MontoDolares, p.Cotizacion, p.Fecha)).ToList());
    }

    /// <summary>Planilla de cobros: los recibos con lo cobrado por cada medio.</summary>
    public async Task<IReadOnlyList<ReciboResumenDto>> RecibosAsync(FiltroRecibosDto filtro, CancellationToken ct = default)
    {
        var consulta = contexto.Recibos.AsNoTracking().Visibles(Modo);
        if (filtro.Desde is { } desde)
        {
            consulta = consulta.Where(r => r.Fecha >= desde);
        }

        if (filtro.Hasta is { } hasta)
        {
            consulta = consulta.Where(r => r.Fecha <= hasta);
        }

        if (!filtro.Anulados)
        {
            consulta = consulta.Where(r => !r.Anulado);
        }

        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            var clientes = await contexto.Clientes.IdsPorTextoAsync(filtro.Texto, ct);
            consulta = consulta.Where(r => clientes.Contains(r.ClienteId));
        }

        if (filtro.Numero is { } numero)
        {
            consulta = consulta.Where(r => r.Numero == numero);
        }

        var filas = await consulta.Include(r => r.Pagos).OrderByDescending(r => r.Fecha).ThenByDescending(r => r.RegistradoEn).Take(1000).ToListAsync(ct);
        return filas.Select(r =>
        {
            decimal De(MedioPago medio) => r.Pagos.Where(p => p.Medio == medio).Sum(p => p.Importe);
            return new ReciboResumenDto(r.Id, r.NumeroCompleto, r.Fecha, r.ClienteCodigo, r.RazonSocial, r.Cobrador, De(MedioPago.Efectivo), De(MedioPago.Dolares),
                De(MedioPago.Tarjeta), De(MedioPago.Transferencia), De(MedioPago.Cheque), De(MedioPago.Retencion), r.Total, r.Descuento, r.Anulado, Usuario: r.Usuario);
        }).ToList();
    }

    /// <param name="clientes">null: todos.</param>
    private Task<List<Partida>> PartidasAsync(IReadOnlyCollection<Guid>? clientes, CancellationToken ct) =>
        contexto.PartidasClientesAsync(clientes, Modo, ct);

    private async Task<List<PartidaDto>> RemitosAsync(Guid clienteId, CancellationToken ct)
    {
        var remitos = await contexto.Comprobantes.AsNoTracking().Visibles(Modo)
            .Where(c => c.ClienteId == clienteId && c.Tipo == TipoComprobante.Remito && !c.Anulado && c.Items.Any(i => i.CantidadFacturada < i.Cantidad))
            .Select(c => new { c.Id, c.PuntoVenta, c.Numero, c.Fecha, c.Total })
            .ToListAsync(ct);
        return remitos.Select(c => new PartidaDto(Partida.DeComprobante, c.Id, "RE", "Remito sin facturar", $"{c.PuntoVenta:0000}-{c.Numero:00000000}",
            c.Fecha, null, c.Total, 0, 0, null, null, Informativo: true)).ToList();
    }

    private static Resultado<ReciboDto> Invalido(string campo, string mensaje) => Resultado<ReciboDto>.Invalido(campo, mensaje);
}

internal static class ExtensionesTesoreria
{
    public static IQueryable<Recibo> Visibles(this IQueryable<Recibo> recibos, ModoTrabajo modo) => modo switch
    {
        ModoTrabajo.Blanco => recibos.Where(r => r.Circuito == Circuito.Blanco),
        ModoTrabajo.Negro => recibos.Where(r => r.Circuito == Circuito.Negro),
        _ => recibos,
    };

    public static IQueryable<Cheque> Visibles(this IQueryable<Cheque> cheques, ModoTrabajo modo) => modo switch
    {
        ModoTrabajo.Blanco => cheques.Where(c => c.Circuito == Circuito.Blanco),
        ModoTrabajo.Negro => cheques.Where(c => c.Circuito == Circuito.Negro),
        _ => cheques,
    };

    public static IQueryable<ChequePropio> Visibles(this IQueryable<ChequePropio> cheques, ModoTrabajo modo) => modo switch
    {
        ModoTrabajo.Blanco => cheques.Where(c => c.Circuito == Circuito.Blanco),
        ModoTrabajo.Negro => cheques.Where(c => c.Circuito == Circuito.Negro),
        _ => cheques,
    };

    public static IQueryable<SaldoInicial> Visibles(this IQueryable<SaldoInicial> saldos, ModoTrabajo modo) => modo switch
    {
        ModoTrabajo.Blanco => saldos.Where(s => s.Circuito == Circuito.Blanco),
        ModoTrabajo.Negro => saldos.Where(s => s.Circuito == Circuito.Negro),
        _ => saldos,
    };

    internal static MovimientoCuenta Movimiento(SaldoInicial s) =>
        new(s.Fecha, MovimientoCuenta.Comienzo(s.Fecha), $"{s.Nombre} (saldo inicial)", $"{s.Tipo} {s.Numero}", s.Importe);

    /// <param name="pagado">Lo que ya se aplicó a cada saldo.</param>
    internal static IEnumerable<Partida> Partidas(IEnumerable<SaldoInicial> saldos, IReadOnlyDictionary<Guid, decimal> pagado) =>
        saldos.Select(s => new Partida(Partida.DeSaldoInicial, s.Id, (s.ClienteId ?? s.ProveedorId)!.Value, s.Tipo, $"{s.Nombre} (saldo inicial)", s.Numero, s.Fecha,
            s.Importe > 0 ? s.FechaVencimiento ?? s.Fecha : null, s.Importe, pagado.GetValueOrDefault(s.Id)));

    /// <summary>Lo que se debe y lo que quedó a cuenta, comprobante por comprobante.</summary>
    internal static async Task<List<Partida>> PartidasClientesAsync(this ErpDbContext contexto, IReadOnlyCollection<Guid>? clientes, ModoTrabajo modo, CancellationToken ct)
    {
        var aplicado = contexto.AplicacionesRecibo.Where(a => !a.Recibo!.Anulado);
        var comprobantes = await contexto.Comprobantes.AsNoTracking().Visibles(modo)
            .Where(c => c.ImporteCuentaCorriente != 0 && (clientes == null || clientes.Contains(c.ClienteId)))
            .Select(c => new
            {
                c.Id, c.ClienteId, c.Tipo, c.Circuito, c.Letra, c.PuntoVenta, c.Numero, c.Fecha, c.FechaVencimiento, c.ClaseComprobante,
                Total = c.ImporteCuentaCorriente,
                Pagado = aplicado.Where(a => a.ComprobanteId == c.Id).Sum(a => (decimal?)(a.Importe + a.Descuento)) ?? 0,
            })
            .ToListAsync(ct);
        var recibos = await contexto.Recibos.AsNoTracking().Visibles(modo)
            .Where(r => !r.Anulado && r.ACuenta > 0 && (clientes == null || clientes.Contains(r.ClienteId)))
            .Select(r => new
            {
                r.Id, r.ClienteId, r.PuntoVenta, r.Numero, r.Fecha, r.ACuenta,
                Usado = aplicado.Where(a => a.ReciboOrigenId == r.Id).Sum(a => (decimal?)a.Importe) ?? 0,
            })
            .ToListAsync(ct);
        var cheques = await contexto.Cheques.AsNoTracking().Visibles(modo)
            .Where(c => c.Estado == EstadoCheque.Rechazado && (clientes == null || clientes.Contains(c.ClienteId)))
            .Select(c => new
            {
                c.Id, c.ClienteId, c.Banco, c.Numero, c.FechaRechazo, c.Importe,
                Pagado = aplicado.Where(a => a.ChequeId == c.Id).Sum(a => (decimal?)(a.Importe + a.Descuento)) ?? 0,
            })
            .ToListAsync(ct);
        var iniciales = await contexto.SaldosIniciales.AsNoTracking().Visibles(modo)
            .Where(s => s.ClienteId != null && (clientes == null || clientes.Contains(s.ClienteId.Value))).ToListAsync(ct);
        var pagadoInicial = iniciales.Count == 0 ? [] : await aplicado.Where(a => a.SaldoInicialId != null).GroupBy(a => a.SaldoInicialId!.Value)
            .Select(g => new { g.Key, Pagado = g.Sum(a => a.Importe + a.Descuento) }).ToDictionaryAsync(g => g.Key, g => g.Pagado, ct);
        return comprobantes.Select(c => new Partida(Partida.DeComprobante, c.Id, c.ClienteId, c.Tipo.Abreviatura(c.Letra), c.Tipo.Nombre(c.Circuito),
                $"{c.PuntoVenta:0000}-{c.Numero:00000000}", c.Fecha, c.Total > 0 ? c.FechaVencimiento ?? c.Fecha : null, c.Total, c.Pagado, c.ClaseComprobante))
            .Concat(recibos.Select(r => new Partida(Partida.DeRecibo, r.Id, r.ClienteId, "R", "Recibo a cuenta",
                $"{r.PuntoVenta:0000}-{r.Numero:00000000}", r.Fecha, null, -r.ACuenta, r.Usado, null)))
            .Concat(cheques.Select(c => new Partida(Partida.DeCheque, c.Id, c.ClienteId, "CHR", "Cheque rechazado",
                $"{c.Banco} {c.Numero}", c.FechaRechazo!.Value, c.FechaRechazo, c.Importe, c.Pagado, null)))
            .Concat(Partidas(iniciales, pagadoInicial))
            .ToList();
    }

    /// <summary>
    /// Por qué hoy el cliente no puede comprar en cuenta corriente, o null si puede: la cuenta está deshabilitada, o debe
    /// algo vencido hace más de los días que se le permiten.
    /// </summary>
    public static async Task<string?> BloqueoCuentaAsync(this ErpDbContext contexto, Cliente cliente, ModoTrabajo modo, DateOnly hoy, CancellationToken ct)
    {
        if (!cliente.CuentaCorriente)
        {
            return null;
        }

        if (cliente.CuentaDeshabilitada)
        {
            return "Tiene la cuenta corriente deshabilitada temporalmente: se le factura solo de contado.";
        }

        if (cliente.DiasVencidosMaximo is not { } maximo)
        {
            return null;
        }

        var vencida = (await contexto.PartidasClientesAsync([cliente.Id], modo, ct))
            .Where(p => p.Deuda > Cuentas.Tolerancia && p.Vencimiento is { } v && hoy.DayNumber - v.DayNumber > maximo)
            .MinBy(p => p.Vencimiento);
        return vencida is null ? null
            : $"Debe {vencida.Nombre} {vencida.Numero}, vencida hace {hoy.DayNumber - vencida.Vencimiento!.Value.DayNumber} días (el máximo es {maximo}): se le factura solo de contado.";
    }

    /// <summary>En cartera, o ya usados pero con la acreditación por delante: todavía pueden volver rechazados.</summary>
    public static IQueryable<Cheque> SinCobrar(this IQueryable<Cheque> cheques, DateOnly hoy) => cheques.Where(c => c.Estado == EstadoCheque.EnCartera
        || ((c.Estado == EstadoCheque.Depositado || c.Estado == EstadoCheque.Entregado) && (c.FechaClearing ?? c.FechaCheque) >= hoy));

    /// <summary>Lo que debe el cliente (comprobantes y cheques rechazados menos cobranzas) y sus cheques sin cobrar.</summary>
    public static async Task<(decimal Saldo, decimal Cheques)> SaldoClienteAsync(this ErpDbContext contexto, Guid clienteId, ModoTrabajo modo, DateOnly hoy, CancellationToken ct)
    {
        var comprobantes = await contexto.Comprobantes.Visibles(modo).Where(c => c.ClienteId == clienteId).SumAsync(c => (decimal?)c.ImporteCuentaCorriente, ct) ?? 0;
        var cobrado = await contexto.Recibos.Visibles(modo).Where(r => r.ClienteId == clienteId && !r.Anulado).SumAsync(r => (decimal?)(r.Total + r.Descuento), ct) ?? 0;
        var cheques = contexto.Cheques.Visibles(modo).Where(c => c.ClienteId == clienteId);
        var rechazados = await cheques.Where(c => c.Estado == EstadoCheque.Rechazado).SumAsync(c => (decimal?)c.Importe, ct) ?? 0;
        var sinCobrar = await cheques.SinCobrar(hoy).SumAsync(c => (decimal?)c.Importe, ct) ?? 0;
        var iniciales = await contexto.SaldosIniciales.Visibles(modo).Where(s => s.ClienteId == clienteId).SumAsync(s => (decimal?)s.Importe, ct) ?? 0;
        return (comprobantes + iniciales - cobrado + rechazados, sinCobrar);
    }

    /// <summary>
    /// Lo que falta facturar de las notas de pedido y los remitos del cliente: todavía no es deuda, pero ocupa límite de
    /// crédito. De un pedido facturado en parte cuenta solo el resto.
    /// </summary>
    /// <param name="excluir">Un pedido que no se cuenta (el que se está corrigiendo).</param>
    /// <param name="seFactura">Cantidades que se están facturando ahora, por renglón de origen.</param>
    public static async Task<decimal> SinFacturarAsync(this ErpDbContext contexto, Guid clienteId, ModoTrabajo modo, CancellationToken ct,
        Guid? excluir = null, IReadOnlyDictionary<long, decimal>? seFactura = null)
    {
        var pedidos = await contexto.Comprobantes.AsNoTracking().Visibles(modo)
            .Where(c => c.ClienteId == clienteId && !c.Anulado && c.Id != excluir
                && (c.Tipo == TipoComprobante.NotaPedido || c.Tipo == TipoComprobante.Remito)
                && c.Items.Any(i => i.CantidadFacturada < i.Cantidad))
            .Select(c => new { c.Total, Items = c.Items.Select(i => new { i.Id, i.Cantidad, i.CantidadFacturada, i.TotalNeto }).ToList() })
            .ToListAsync(ct);
        return pedidos.Sum(p => Comprobante.ParteSinFacturar(p.Total,
            p.Items.Select(i => (i.Cantidad, i.CantidadFacturada + (seFactura?.GetValueOrDefault(i.Id) ?? 0), i.TotalNeto))));
    }
}
