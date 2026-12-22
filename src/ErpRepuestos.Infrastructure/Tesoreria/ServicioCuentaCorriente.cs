using System.Globalization;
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
    private const decimal Tolerancia = 0.01m;
    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-AR");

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
        var conVencimiento = partidas.Where(p => p.Deuda > 0 && p.Vencimiento is not null).ToList();
        var peso = conVencimiento.Sum(p => p.Deuda);
        return new CuentaCorrienteDto(cliente.Id, cliente.Codigo, cliente.RazonSocial, cliente.Cuit, cliente.Telefono, cliente.CuentaCorriente,
            visibles.OrderBy(p => p.Fecha).ThenBy(p => p.Numero).ToList(), cheques, comprobantes, totalCheques, comprobantes + totalCheques,
            cliente.LimiteCredito, cliente.LimiteCredito - comprobantes - totalCheques,
            peso == 0 ? null : Math.Round(conVencimiento.Sum(p => p.Deuda * (p.Vencimiento!.Value.DayNumber - Hoy.DayNumber)) / peso, 2));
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

        var todos = comprobantes.Select(c => (c.Fecha, c.RegistradoEn, Movimiento: c.Tipo.Nombre(c.Circuito),
                Comprobante: Comprobante.FormatoNumero(c.Tipo, c.Letra, c.PuntoVenta, c.Numero), Moneda: c.Moneda.ToString(), c.Cotizacion, c.Importe))
            .Concat(recibos.Where(r => r.Total != 0).Select(r => (r.Fecha, r.RegistradoEn, "Recibo", Recibo.FormatoNumero(r.PuntoVenta, r.Numero), "Pesos", (decimal?)null, -r.Total)))
            .Concat(recibos.Where(r => r.Descuento != 0).Select(r => (r.Fecha, r.RegistradoEn, "Descuento por pago", Recibo.FormatoNumero(r.PuntoVenta, r.Numero), "Pesos", (decimal?)null, -r.Descuento)))
            .Concat(rechazados.Select(c => (c.Fecha, new DateTimeOffset(c.Fecha.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero), "Cheque rechazado",
                $"{c.Banco} {c.Numero}", "Pesos", (decimal?)null, c.Importe)))
            .OrderBy(m => m.Item1).ThenBy(m => m.Item2)
            .ToList();

        var inicial = todos.Where(m => desde is { } d && m.Item1 < d).Sum(m => m.Item7);
        var saldo = inicial;
        var filas = new List<MovimientoCuentaDto>();
        foreach (var (fecha, registrado, movimiento, numero, moneda, cotizacion, importe) in todos.Where(m => (desde is null || m.Item1 >= desde) && (hasta is null || m.Item1 <= hasta)))
        {
            saldo += importe;
            filas.Add(new MovimientoCuentaDto(fecha, registrado, movimiento, numero, moneda, cotizacion, Math.Max(importe, 0), Math.Max(-importe, 0), saldo));
        }

        return new MovimientosCuentaDto(inicial, filas, filas.Sum(f => f.Debe), filas.Sum(f => f.Haber), saldo);
    }

    /// <summary>Todos los clientes con saldo, por antigüedad.</summary>
    /// <param name="texto">Razón social (parte) o código exacto.</param>
    public async Task<IReadOnlyList<DeudaDto>> DeudasAsync(string? texto, string? vendedor, bool soloVencidas, CancellationToken ct = default)
    {
        var clientes = contexto.Clientes.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(texto))
        {
            var limpio = texto.Trim();
            var patron = Busqueda.Contiene(limpio);
            clientes = clientes.Where(c => c.Codigo == limpio || EF.Functions.ILike(c.RazonSocial, patron, "\\"));
        }

        if (!string.IsNullOrWhiteSpace(vendedor))
        {
            clientes = clientes.Where(c => c.Vendedor == vendedor);
        }

        var datos = await clientes.Select(c => new { c.Id, c.Codigo, c.RazonSocial, c.Telefono, c.Vendedor }).ToDictionaryAsync(c => c.Id, ct);
        var filtra = !string.IsNullOrWhiteSpace(texto) || !string.IsNullOrWhiteSpace(vendedor);
        var partidas = await PartidasAsync(filtra ? datos.Keys.ToList() : null, ct);
        var cobros = await contexto.Recibos.AsNoTracking().Visibles(Modo).Where(r => !r.Anulado && r.Total > 0)
            .GroupBy(r => r.ClienteId).Select(g => new { g.Key, Fecha = g.Max(r => r.Fecha) }).ToDictionaryAsync(g => g.Key, g => g.Fecha, ct);
        return partidas.Where(p => p.Deuda != 0).GroupBy(p => p.ClienteId)
            .Select(g =>
            {
                var c = datos[g.Key];
                decimal Tramo(int desde, int hasta) => g.Where(p => p.Deuda > 0 && Dias(p) >= desde && Dias(p) <= hasta).Sum(p => p.Deuda);
                return new DeudaDto(c.Id, c.Codigo, c.RazonSocial, c.Telefono, c.Vendedor, Tramo(int.MinValue, 0), Tramo(1, 30), Tramo(31, 60),
                    Tramo(61, 90), Tramo(91, int.MaxValue), g.Where(p => p.Deuda < 0).Sum(p => p.Deuda), g.Sum(p => p.Deuda),
                    cobros.TryGetValue(c.Id, out var fecha) ? fecha : null);
            })
            .Where(d => !soloVencidas || d.Hasta30 + d.Hasta60 + d.Hasta90 + d.Mas90 > 0)
            .OrderByDescending(d => d.Saldo).ToList();

        int Dias(Partida p) => Hoy.DayNumber - (p.Vencimiento ?? p.Fecha).DayNumber;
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

        var partidas = (await PartidasAsync([cliente.Id], ct)).ToDictionary(p => (p.Origen, p.Id));
        var aplicaciones = new List<AplicacionRecibo>();
        foreach (var a in (pedido.Aplicaciones ?? []).Where(a => a.Importe != 0 || a.Descuento != 0))
        {
            if (!partidas.Remove((a.Origen, a.Id), out var p) || p.Deuda == 0)
            {
                return Invalido("aplicaciones", "Uno de los comprobantes ya está pago o no es del cliente. Actualizá la cuenta.");
            }

            if (decimal.Round(a.Importe, 2) != a.Importe || decimal.Round(a.Descuento, 2) != a.Descuento)
            {
                return Invalido("aplicaciones", $"{p.Numero}: los importes admiten hasta 2 decimales.");
            }

            if (a.Descuento < 0 || (a.Descuento > 0 && p.Deuda < 0))
            {
                return Invalido("aplicaciones", $"{p.Numero}: el descuento va en positivo y solo sobre lo que debe.");
            }

            if (a.Importe != 0 && Math.Sign(a.Importe) != Math.Sign(p.Deuda))
            {
                return Invalido("aplicaciones", p.Deuda < 0
                    ? $"{p.Numero} es un crédito a favor del cliente: va en negativo."
                    : $"{p.Numero}: el pago tiene que ser mayor a cero.");
            }

            if (Math.Abs(a.Importe + a.Descuento) > Math.Abs(p.Deuda) + Tolerancia)
            {
                return Invalido("aplicaciones", $"{p.Numero}: se paga {Pesos(a.Importe + a.Descuento)} y debe {Pesos(p.Deuda)}.");
            }

            aplicaciones.Add(new AplicacionRecibo
            {
                ComprobanteId = p.Origen == Partida.DeComprobante ? p.Id : null,
                ReciboOrigenId = p.Origen == Partida.DeRecibo ? p.Id : null,
                ChequeId = p.Origen == Partida.DeCheque ? p.Id : null,
                Importe = a.Importe,
                Descuento = a.Descuento,
            });
        }

        await contexto.AsignarCuentasAsync(pagos, ct);
        var total = pagos.Sum(p => p.Importe);
        var aplicado = aplicaciones.Sum(a => a.Importe);
        if (aplicaciones.Count == 0 && total == 0)
        {
            return Invalido("aplicaciones", "Cargá cuánto se paga de cada comprobante, o un pago a cuenta.");
        }

        if (aplicado > total + Tolerancia || aplicado < -Tolerancia)
        {
            return Invalido("pagos", aplicado < 0
                ? "Los créditos usados superan lo que se paga."
                : $"Lo cobrado ({Pesos(total)}) no alcanza para lo que se paga ({Pesos(aplicado)}). Faltan {Pesos(aplicado - total)}.");
        }

        var recibo = new Recibo
        {
            Circuito = circuito,
            PuntoVenta = opciones.PuntoVenta(circuito),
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
        await contexto.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtext({"recibo" + circuito}))", ct);
        recibo.Numero = 1 + (await contexto.Recibos.Where(r => r.Circuito == circuito && r.PuntoVenta == recibo.PuntoVenta).MaxAsync(r => (long?)r.Numero, ct) ?? 0);
        contexto.Recibos.Add(recibo);
        foreach (var (pago, dato) in pagos.Zip(pedido.Pagos!))
        {
            if (pago.Medio == MedioPago.Cheque)
            {
                var cheque = LectorPagos.Cheque(pago, dato.Cheque, cliente, circuito, fecha);
                cheque.ReciboId = recibo.Id;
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
            .ToDictionary(c => c.Id, c => c.NumeroCompleto);
        foreach (var x in await contexto.Recibos.AsNoTracking().Where(x => idsRecibos.Contains(x.Id)).ToListAsync(ct))
        {
            nombres[x.Id] = $"{x.NumeroCompleto} (a cuenta)";
        }

        foreach (var c in await contexto.Cheques.AsNoTracking().Where(c => idsCheques.Contains(c.Id)).ToListAsync(ct))
        {
            nombres[c.Id] = $"Cheque rechazado {c.Banco} {c.Numero}";
        }

        return new ReciboDto(r.Id, r.NumeroCompleto, r.Fecha, r.RegistradoEn, r.Usuario, r.Cobrador, r.ClienteId, r.ClienteCodigo, r.RazonSocial, r.Cuit,
            r.Total, r.Descuento, r.ACuenta, r.Observaciones, r.Anulado, r.MotivoAnulacion, r.AnuladoPor, r.AnuladoEn,
            r.Aplicaciones.OrderBy(a => a.Id).Select(a => new AplicacionReciboDto(nombres[(a.ComprobanteId ?? a.ReciboOrigenId ?? a.ChequeId)!.Value], a.Importe, a.Descuento)).ToList(),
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
            var texto = filtro.Texto.Trim();
            var patron = Busqueda.Contiene(texto);
            var numero = long.TryParse(texto, out var n) ? n : -1;
            consulta = consulta.Where(r => EF.Functions.ILike(r.RazonSocial, patron, "\\") || r.ClienteCodigo == texto || r.Numero == numero);
        }

        var filas = await consulta.Include(r => r.Pagos).OrderByDescending(r => r.Fecha).ThenByDescending(r => r.RegistradoEn).Take(1000).ToListAsync(ct);
        return filas.Select(r =>
        {
            decimal De(MedioPago medio) => r.Pagos.Where(p => p.Medio == medio).Sum(p => p.Importe);
            return new ReciboResumenDto(r.Id, r.NumeroCompleto, r.Fecha, r.ClienteCodigo, r.RazonSocial, r.Cobrador, De(MedioPago.Efectivo), De(MedioPago.Dolares),
                De(MedioPago.Tarjeta), De(MedioPago.Transferencia), De(MedioPago.Cheque), De(MedioPago.Retencion), r.Total, r.Descuento, r.Anulado);
        }).ToList();
    }

    /// <param name="clientes">null: todos.</param>
    private async Task<List<Partida>> PartidasAsync(IReadOnlyCollection<Guid>? clientes, CancellationToken ct)
    {
        var aplicado = contexto.AplicacionesRecibo.Where(a => !a.Recibo!.Anulado);
        var comprobantes = await contexto.Comprobantes.AsNoTracking().Visibles(Modo)
            .Where(c => c.ImporteCuentaCorriente != 0 && (clientes == null || clientes.Contains(c.ClienteId)))
            .Select(c => new
            {
                c.Id, c.ClienteId, c.Tipo, c.Circuito, c.Letra, c.PuntoVenta, c.Numero, c.Fecha, c.FechaVencimiento, c.ClaseComprobante,
                Total = c.ImporteCuentaCorriente,
                Pagado = aplicado.Where(a => a.ComprobanteId == c.Id).Sum(a => (decimal?)(a.Importe + a.Descuento)) ?? 0,
            })
            .ToListAsync(ct);
        var recibos = await contexto.Recibos.AsNoTracking().Visibles(Modo)
            .Where(r => !r.Anulado && r.ACuenta > 0 && (clientes == null || clientes.Contains(r.ClienteId)))
            .Select(r => new
            {
                r.Id, r.ClienteId, r.PuntoVenta, r.Numero, r.Fecha, r.ACuenta,
                Usado = aplicado.Where(a => a.ReciboOrigenId == r.Id).Sum(a => (decimal?)a.Importe) ?? 0,
            })
            .ToListAsync(ct);
        var cheques = await contexto.Cheques.AsNoTracking().Visibles(Modo)
            .Where(c => c.Estado == EstadoCheque.Rechazado && (clientes == null || clientes.Contains(c.ClienteId)))
            .Select(c => new
            {
                c.Id, c.ClienteId, c.Banco, c.Numero, c.FechaRechazo, c.Importe,
                Pagado = aplicado.Where(a => a.ChequeId == c.Id).Sum(a => (decimal?)(a.Importe + a.Descuento)) ?? 0,
            })
            .ToListAsync(ct);
        return comprobantes.Select(c => new Partida(Partida.DeComprobante, c.Id, c.ClienteId, c.Tipo.Abreviatura(c.Letra), c.Tipo.Nombre(c.Circuito),
                $"{c.PuntoVenta:0000}-{c.Numero:00000000}", c.Fecha, c.Total > 0 ? c.FechaVencimiento ?? c.Fecha : null, c.Total, c.Pagado, c.ClaseComprobante))
            .Concat(recibos.Select(r => new Partida(Partida.DeRecibo, r.Id, r.ClienteId, "R", "Recibo a cuenta",
                $"{r.PuntoVenta:0000}-{r.Numero:00000000}", r.Fecha, null, -r.ACuenta, r.Usado, null)))
            .Concat(cheques.Select(c => new Partida(Partida.DeCheque, c.Id, c.ClienteId, "CHR", "Cheque rechazado",
                $"{c.Banco} {c.Numero}", c.FechaRechazo!.Value, c.FechaRechazo, c.Importe, c.Pagado, null)))
            .ToList();
    }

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

    private static string Pesos(decimal importe) => importe.ToString("C2", Cultura);

    private sealed record Partida(string Origen, Guid Id, Guid ClienteId, string Tipo, string Nombre, string Numero, DateOnly Fecha, DateOnly? Vencimiento,
        decimal Total, decimal Pagado, string? Clase)
    {
        public const string DeComprobante = "Comprobante";
        public const string DeRecibo = "Recibo";
        public const string DeCheque = "Cheque";

        public decimal Deuda => Total - Pagado;

        public PartidaDto ADto(DateOnly hoy) => new(Origen, Id, Tipo, Nombre, Numero, Fecha, Vencimiento, Total, Pagado, Deuda,
            Vencimiento is { } v ? hoy.DayNumber - v.DayNumber : null, Clase);
    }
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
        return (comprobantes - cobrado + rechazados, sinCobrar);
    }
}
