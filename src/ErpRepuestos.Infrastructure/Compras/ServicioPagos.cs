using ErpRepuestos.Contratos.Tesoreria;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Compras;
using ErpRepuestos.Domain.Tesoreria;
using ErpRepuestos.Domain.Ventas;
using ErpRepuestos.Infrastructure.Auditoria;
using ErpRepuestos.Infrastructure.Comun;
using ErpRepuestos.Infrastructure.Persistencia;
using ErpRepuestos.Infrastructure.Tesoreria;
using ErpRepuestos.Infrastructure.Ventas;
using Microsoft.EntityFrameworkCore;

namespace ErpRepuestos.Infrastructure.Compras;

/// <summary>
/// Cuenta corriente de proveedores: qué se le debe a cada uno, los movimientos y los pagos. Es el espejo de la de
/// clientes; cambia con qué se paga: cheques de la cartera, que salen, y cheques propios, que se emiten.
/// </summary>
public sealed class ServicioPagos(
    ErpDbContext contexto, IUsuarioActual usuario, IModoActual modoActual, OpcionesVentas opciones, ServicioBancos bancos, TimeProvider reloj)
{
    private DateOnly Hoy => DateOnly.FromDateTime(reloj.GetLocalNow().DateTime);

    private ModoTrabajo Modo => modoActual.Modo;

    /// <param name="todas">También lo ya saldado.</param>
    public async Task<CuentaCorrienteDto?> ObtenerAsync(Guid proveedorId, bool todas, CancellationToken ct = default)
    {
        var proveedor = await contexto.Proveedores.AsNoTracking().FirstOrDefaultAsync(p => p.Id == proveedorId, ct);
        if (proveedor is null)
        {
            return null;
        }

        var partidas = await PartidasAsync([proveedorId], ct);
        var terceros = await contexto.Cheques.AsNoTracking().Visibles(Modo).SinCobrar(Hoy).Where(c => c.ProveedorId == proveedorId)
            .Select(c => new ChequeCuentaDto(c.Id, c.Banco, c.Numero, c.FechaEgreso!.Value, c.FechaCheque, c.Importe, "De terceros"))
            .ToListAsync(ct);
        var propios = await contexto.ChequesPropios.AsNoTracking().Visibles(Modo).Where(c => c.ProveedorId == proveedorId && c.Estado == EstadoChequePropio.Pendiente)
            .Select(c => new { c.Id, c.Cuenta!.Nombre, c.Numero, c.FechaEmision, c.FechaCheque, c.Importe })
            .ToListAsync(ct);
        var cheques = terceros.Concat(propios.Select(c => new ChequeCuentaDto(c.Id, c.Nombre, c.Numero.ToString("00000000"), c.FechaEmision, c.FechaCheque, c.Importe, "Propio")))
            .OrderBy(c => c.FechaCheque).ToList();
        var comprobantes = partidas.Sum(p => p.Deuda);
        var totalCheques = cheques.Sum(c => c.Importe);
        return new CuentaCorrienteDto(proveedor.Id, proveedor.Codigo, proveedor.RazonSocial, proveedor.Cuit, proveedor.Telefono, proveedor.CuentaCorriente,
            partidas.Where(p => todas || p.Deuda != 0).OrderBy(p => p.Fecha).ThenBy(p => p.Numero).Select(p => p.ADto(Hoy)).ToList(), cheques,
            comprobantes, totalCheques, comprobantes + totalCheques, proveedor.LimiteCredito, proveedor.LimiteCredito - comprobantes - totalCheques,
            Cuentas.DiasPonderados(partidas, Hoy));
    }

    /// <summary>Lo que se le debe va al haber y lo que se le paga, al debe. El saldo positivo es deuda nuestra.</summary>
    public async Task<MovimientosCuentaDto> MovimientosAsync(Guid proveedorId, DateOnly? desde, DateOnly? hasta, CancellationToken ct = default)
    {
        var comprobantes = await contexto.Compras.AsNoTracking().Visibles(Modo)
            .Where(c => c.ProveedorId == proveedorId && !c.Anulado && c.ImporteCuentaCorriente != 0)
            .Select(c => new { c.Fecha, c.RegistradoEn, c.Tipo, c.Letra, c.PuntoVenta, c.Numero, c.Moneda, c.Cotizacion, Importe = c.ImporteCuentaCorriente })
            .ToListAsync(ct);
        var pagos = await contexto.PagosProveedor.AsNoTracking().Visibles(Modo).Where(p => p.ProveedorId == proveedorId && !p.Anulado)
            .Select(p => new { p.Fecha, p.RegistradoEn, p.PuntoVenta, p.Numero, p.Total, p.Descuento })
            .ToListAsync(ct);
        var rechazados = (await PartidasAsync([proveedorId], ct)).Where(p => p.Origen is Partida.DeCheque or Partida.DeChequePropio);

        var iniciales = await contexto.SaldosIniciales.AsNoTracking().Visibles(Modo).Where(s => s.ProveedorId == proveedorId).ToListAsync(ct);

        return Cuentas.Movimientos(
            comprobantes.Select(c => new MovimientoCuenta(c.Fecha, c.RegistradoEn, c.Tipo.Nombre(), ComprobanteCompra.FormatoNumero(c.Tipo, c.Letra, c.PuntoVenta, c.Numero),
                    c.Importe, c.Moneda.ToString(), c.Cotizacion))
                .Concat(pagos.Where(p => p.Total != 0).Select(p => new MovimientoCuenta(p.Fecha, p.RegistradoEn, "Pago", PagoProveedor.FormatoNumero(p.PuntoVenta, p.Numero), -p.Total)))
                .Concat(pagos.Where(p => p.Descuento != 0).Select(p => new MovimientoCuenta(p.Fecha, p.RegistradoEn, "Descuento por pago", PagoProveedor.FormatoNumero(p.PuntoVenta, p.Numero), -p.Descuento)))
                .Concat(rechazados.Select(c => new MovimientoCuenta(c.Fecha, MovimientoCuenta.Comienzo(c.Fecha), c.Nombre, c.Numero, c.Total)))
                .Concat(iniciales.Select(ExtensionesTesoreria.Movimiento)),
            desde, hasta, alHaber: true);
    }

    /// <summary>Todos los proveedores con saldo, por antigüedad.</summary>
    /// <param name="texto">Código, CUIT o palabras del nombre.</param>
    public async Task<IReadOnlyList<DeudaDto>> DeudasAsync(string? texto, bool soloVencidas, CancellationToken ct = default)
    {
        var proveedores = contexto.Proveedores.AsNoTracking();
        var filtra = !string.IsNullOrWhiteSpace(texto);
        proveedores = await proveedores.FiltrarPorTextoAsync(texto, ct);

        var datos = await proveedores.Select(p => new { p.Id, p.Codigo, p.RazonSocial, p.Telefono }).ToDictionaryAsync(p => p.Id, ct);
        var partidas = await PartidasAsync(filtra ? datos.Keys.ToList() : null, ct);
        var ultimos = await contexto.PagosProveedor.AsNoTracking().Visibles(Modo).Where(p => !p.Anulado && p.Total > 0)
            .GroupBy(p => p.ProveedorId).Select(g => new { g.Key, Fecha = g.Max(p => p.Fecha) }).ToDictionaryAsync(g => g.Key, g => g.Fecha, ct);
        return partidas.Where(p => p.Deuda != 0).GroupBy(p => p.TitularId)
            .Select(g => Cuentas.Deuda(g.ToList(), Hoy, g.Key, datos[g.Key].Codigo, datos[g.Key].RazonSocial, datos[g.Key].Telefono, null,
                ultimos.TryGetValue(g.Key, out var fecha) ? fecha : null))
            .Where(d => !soloVencidas || d.TieneVencido())
            .OrderByDescending(d => d.Saldo).ToList();
    }

    public async Task<Resultado<ReciboDto>> PagarAsync(NuevoReciboDto pedido, CancellationToken ct = default)
    {
        if (Modo == ModoTrabajo.Gris)
        {
            return Invalido("modo", "En modo gris no se paga: solo se consulta.");
        }

        var circuito = Modo == ModoTrabajo.Negro ? Circuito.Negro : Circuito.Blanco;
        var fecha = pedido.Fecha ?? Hoy;
        if (fecha > Hoy)
        {
            return Invalido("fecha", "La fecha del pago no puede ser futura.");
        }

        if (pedido.Observaciones?.Length > 1000)
        {
            return Invalido("observaciones", "Las observaciones admiten hasta 1000 caracteres.");
        }

        await using var transaccion = await contexto.Database.BeginTransactionAsync(ct);

        // El proveedor queda bloqueado hasta el final: dos pagos a la vez no pagan dos veces lo mismo.
        var proveedor = await contexto.Proveedores.FromSqlInterpolated($"SELECT * FROM proveedores WHERE id = {pedido.TitularId} FOR UPDATE")
            .AsNoTracking().FirstOrDefaultAsync(ct);
        if (proveedor is null)
        {
            return Invalido("proveedorId", "Elegí el proveedor.");
        }

        var (leidas, malaAplicacion) = Cuentas.LeerAplicaciones(pedido.Aplicaciones, await PartidasAsync([proveedor.Id], ct));
        if (malaAplicacion is not null)
        {
            return Invalido("aplicaciones", malaAplicacion);
        }

        var pago = new PagoProveedor
        {
            Circuito = circuito,
            PuntoVenta = await contexto.PuntoVentaAsync(opciones, circuito, ct),
            Fecha = fecha,
            RegistradoEn = reloj.GetUtcNow(),
            Usuario = usuario.Nombre,
            Responsable = LectorPagos.Texto(pedido.Cobrador, 100),
            ProveedorId = proveedor.Id,
            ProveedorCodigo = proveedor.Codigo,
            RazonSocial = proveedor.RazonSocial,
            Cuit = proveedor.Cuit,
            Descuento = leidas.Sum(a => a.Descuento),
            Observaciones = LectorPagos.Texto(pedido.Observaciones, 1000),
            Aplicaciones = leidas.Select(a => new AplicacionPago
            {
                CompraId = a.Partida.Origen == Partida.DeComprobante ? a.Partida.Id : null,
                PagoOrigenId = a.Partida.Origen == Partida.DeRecibo ? a.Partida.Id : null,
                ChequeId = a.Partida.Origen == Partida.DeCheque ? a.Partida.Id : null,
                ChequePropioId = a.Partida.Origen == Partida.DeChequePropio ? a.Partida.Id : null,
                SaldoInicialId = a.Partida.Origen == Partida.DeSaldoInicial ? a.Partida.Id : null,
                Importe = a.Importe,
                Descuento = a.Descuento,
            }).ToList(),
        };

        for (var n = 0; n < (pedido.Pagos?.Count ?? 0); n++)
        {
            if (await AgregarMedioAsync(pago, pedido.Pagos![n], ct) is { } error)
            {
                return Invalido($"pagos[{n}]", error);
            }
        }

        await contexto.AsignarCuentasAsync(pago.Medios, ct);
        pago.Total = pago.Medios.Sum(m => m.Importe);
        var aplicado = pago.Aplicaciones.Sum(a => a.Importe);
        pago.ACuenta = pago.Total - aplicado;
        if (Cuentas.ControlarTotal(pago.Total, aplicado, pago.Aplicaciones.Count > 0) is { } falta)
        {
            return Invalido("pagos", falta);
        }

        pago.Numero = await contexto.TomarNumeroAsync(circuito, Numeracion.OrdenPago, "X", pago.PuntoVenta, ct);
        contexto.PagosProveedor.Add(pago);
        await contexto.SaveChangesAsync(ct);
        await transaccion.CommitAsync(ct);
        contexto.ChangeTracker.Clear();
        return Resultado<ReciboDto>.Ok((await ObtenerPagoAsync(pago.Id, ct))!);
    }

    /// <returns>El error, o null.</returns>
    private async Task<string?> AgregarMedioAsync(PagoProveedor pago, NuevoPagoDto dato, CancellationToken ct)
    {
        switch (dato.Medio)
        {
            case nameof(MedioPago.Cheque):
                return await EntregarChequeAsync(pago, dato, ct);
            case nameof(MedioPago.ChequePropio):
                return await EmitirChequeAsync(pago, dato, ct);
            case nameof(MedioPago.Tarjeta) or nameof(MedioPago.CuentaCorriente):
                return "A un proveedor se le paga con efectivo, dólares, transferencia, cheques o retenciones.";
        }

        var (medio, error) = LectorPagos.Leer<MedioPagoProveedor>(dato, 1, retenciones: true);
        if (error is null)
        {
            pago.Medios.Add(medio!);
        }

        return error;
    }

    /// <summary>Un cheque de terceros sale de la cartera, entero.</summary>
    private async Task<string?> EntregarChequeAsync(PagoProveedor pago, NuevoPagoDto dato, CancellationToken ct)
    {
        if (dato.ChequeId is not { } id)
        {
            return "Elegí el cheque de la cartera.";
        }

        await contexto.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM cheques WHERE id = {id} FOR UPDATE", ct);
        var cheque = await contexto.Cheques.FirstOrDefaultAsync(c => c.Id == id && c.Circuito == pago.Circuito, ct);
        if (cheque is not { Estado: EstadoCheque.EnCartera })
        {
            return cheque is null ? "Elegí el cheque de la cartera." : $"El cheque {cheque.Numero} de {cheque.Banco} ya no está en cartera.";
        }

        if (pago.Fecha < cheque.FechaIngreso)
        {
            return $"El cheque {cheque.Numero} entró el {cheque.FechaIngreso:dd/MM/yyyy}: no se puede entregar antes.";
        }

        cheque.Estado = EstadoCheque.Entregado;
        cheque.FechaEgreso = pago.Fecha;
        cheque.Destino = pago.RazonSocial;
        cheque.ProveedorId = pago.ProveedorId;
        cheque.PagoId = pago.Id;
        pago.Medios.Add(new MedioPagoProveedor
        {
            Medio = MedioPago.Cheque, Importe = cheque.Importe, Detalle = cheque.Banco, Numero = cheque.Numero, Fecha = cheque.FechaCheque, ChequeId = cheque.Id,
        });
        return null;
    }

    private async Task<string?> EmitirChequeAsync(PagoProveedor pago, NuevoPagoDto dato, CancellationToken ct)
    {
        if (!long.TryParse(dato.Numero, out var numero) || dato.Fecha is not { } fecha)
        {
            return "Del cheque propio cargá la cuenta, el número y la fecha.";
        }

        // Dos renglones con el mismo número todavía no están en la base.
        if (contexto.ChequesPropios.Local.Any(c => c.CuentaBancariaId == dato.CuentaId && c.Numero == numero))
        {
            return $"El cheque {numero:00000000} está dos veces.";
        }

        var (cheque, error) = await bancos.PrepararAsync(dato.CuentaId ?? Guid.Empty, numero, dato.Importe, pago.Fecha, fecha, pago.RazonSocial,
            dato.Cheque?.Electronico ?? false, pago.Circuito, ct);
        if (error is not null)
        {
            return error;
        }

        cheque!.ProveedorId = pago.ProveedorId;
        cheque.PagoId = pago.Id;
        contexto.ChequesPropios.Add(cheque);
        pago.Medios.Add(new MedioPagoProveedor
        {
            Medio = MedioPago.ChequePropio, Importe = cheque.Importe, Detalle = cheque.Cuenta!.Nombre, Numero = numero.ToString("00000000"), Fecha = fecha,
            CuentaBancariaId = cheque.CuentaBancariaId, ChequePropioId = cheque.Id,
        });
        return null;
    }

    /// <summary>La deuda vuelve, los cheques de terceros regresan a la cartera y los propios quedan anulados.</summary>
    public async Task<Resultado<ReciboDto>> AnularAsync(Guid id, string? motivo, CancellationToken ct = default)
    {
        if (LectorPagos.Texto(motivo, 300) is not { } texto)
        {
            return Invalido("motivo", "Cargá el motivo de la anulación.");
        }

        await using var transaccion = await contexto.Database.BeginTransactionAsync(ct);
        var pago = await contexto.PagosProveedor.Visibles(Modo).FirstOrDefaultAsync(p => p.Id == id, ct);
        if (pago is null)
        {
            return Resultado<ReciboDto>.NoEncontrado();
        }

        await contexto.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM proveedores WHERE id = {pago.ProveedorId} FOR UPDATE", ct);
        await contexto.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM cheques WHERE pago_id = {id} ORDER BY id FOR UPDATE", ct);
        await contexto.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM cheques_propios WHERE pago_id = {id} ORDER BY id FOR UPDATE", ct);
        await contexto.Entry(pago).ReloadAsync(ct);
        if (Modo == ModoTrabajo.Gris)
        {
            return Invalido("modo", "En modo gris no se anula: solo se consulta.");
        }

        if (pago.Anulado)
        {
            return Invalido("id", "El pago ya está anulado.");
        }

        if (await contexto.AplicacionesPago.AnyAsync(a => a.PagoOrigenId == id && !a.Pago!.Anulado, ct))
        {
            return Invalido("id", "Lo que quedó a cuenta de este pago ya se usó en otro: anulá primero el otro.");
        }

        var terceros = await contexto.Cheques.Where(c => c.PagoId == id).ToListAsync(ct);
        if (terceros.FirstOrDefault(c => c.Estado != EstadoCheque.Entregado) is { } rechazado)
        {
            return Invalido("id", $"El cheque {rechazado.Numero} de {rechazado.Banco} volvió rechazado: deshacé primero el rechazo.");
        }

        var propios = await contexto.ChequesPropios.Where(c => c.PagoId == id).ToListAsync(ct);
        if (propios.FirstOrDefault(c => c.Estado != EstadoChequePropio.Pendiente) is { } usado)
        {
            return Invalido("id", $"El cheque propio {usado.Numero:00000000} ya figura {usado.Estado.ToString().ToLowerInvariant()}: volvelo antes a pendiente.");
        }

        foreach (var cheque in terceros)
        {
            cheque.Estado = EstadoCheque.EnCartera;
            cheque.FechaEgreso = null;
            cheque.Destino = null;
            cheque.ProveedorId = null;
            cheque.PagoId = null;
        }

        foreach (var cheque in propios)
        {
            cheque.Estado = EstadoChequePropio.Anulado;
            cheque.MotivoBaja = LectorPagos.Texto($"Se anuló {pago.NumeroCompleto}: {texto}", 300);
        }

        pago.Anulado = true;
        pago.MotivoAnulacion = texto;
        pago.AnuladoPor = usuario.Nombre;
        pago.AnuladoEn = reloj.GetUtcNow();
        await contexto.SaveChangesAsync(ct);
        await transaccion.CommitAsync(ct);
        contexto.ChangeTracker.Clear();
        return Resultado<ReciboDto>.Ok((await ObtenerPagoAsync(id, ct))!);
    }

    public async Task<ReciboDto?> ObtenerPagoAsync(Guid id, CancellationToken ct = default)
    {
        var p = await contexto.PagosProveedor.AsNoTracking().Visibles(Modo).Include(x => x.Medios).Include(x => x.Aplicaciones).AsSplitQuery().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p is null)
        {
            return null;
        }

        var compras = p.Aplicaciones.Select(a => a.CompraId).OfType<Guid>().ToList();
        var pagos = p.Aplicaciones.Select(a => a.PagoOrigenId).OfType<Guid>().ToList();
        var terceros = p.Aplicaciones.Select(a => a.ChequeId).OfType<Guid>().ToList();
        var propios = p.Aplicaciones.Select(a => a.ChequePropioId).OfType<Guid>().ToList();
        var nombres = (await contexto.Compras.AsNoTracking().Where(c => compras.Contains(c.Id)).ToListAsync(ct)).ToDictionary(c => c.Id, c => (Nombre: c.NumeroCompleto, Total: c.ImporteCuentaCorriente));
        foreach (var x in await contexto.PagosProveedor.AsNoTracking().Where(x => pagos.Contains(x.Id)).ToListAsync(ct))
        {
            nombres[x.Id] = ($"{x.NumeroCompleto} (a cuenta)", -x.ACuenta);
        }

        foreach (var c in await contexto.Cheques.AsNoTracking().Where(c => terceros.Contains(c.Id)).ToListAsync(ct))
        {
            nombres[c.Id] = ($"Cheque rechazado {c.Banco} {c.Numero}", c.Importe);
        }

        foreach (var c in await contexto.ChequesPropios.AsNoTracking().Include(c => c.Cuenta).Where(c => propios.Contains(c.Id)).ToListAsync(ct))
        {
            nombres[c.Id] = ($"Cheque propio rechazado {c.Cuenta!.Nombre} {c.Numero:00000000}", c.Importe);
        }

        var iniciales = p.Aplicaciones.Select(a => a.SaldoInicialId).OfType<Guid>().ToList();
        foreach (var s in await contexto.SaldosIniciales.AsNoTracking().Where(s => iniciales.Contains(s.Id)).ToListAsync(ct))
        {
            nombres[s.Id] = ($"{s.Tipo} {s.Numero} (saldo inicial)", s.Importe);
        }

        return new ReciboDto(p.Id, p.NumeroCompleto, p.Fecha, p.RegistradoEn, p.Usuario, p.Responsable, p.ProveedorId, p.ProveedorCodigo, p.RazonSocial, p.Cuit,
            p.Total, p.Descuento, p.ACuenta, p.Observaciones, p.Anulado, p.MotivoAnulacion, p.AnuladoPor, p.AnuladoEn,
            p.Aplicaciones.OrderBy(a => a.Id)
                .Select(a =>
                {
                    var (nombre, total) = nombres[(a.CompraId ?? a.PagoOrigenId ?? a.ChequeId ?? a.ChequePropioId ?? a.SaldoInicialId)!.Value];
                    return new AplicacionReciboDto(nombre, a.Importe, a.Descuento, total);
                }).ToList(),
            p.Medios.OrderBy(m => m.Id).Select(m => new PagoComprobanteDto(m.Medio.ToString(), m.Importe, m.Detalle, m.Numero, m.Cuotas, m.MontoDolares, m.Cotizacion, m.Fecha)).ToList(),
            (await PonderadosAsync([p], ct))[p.Id]);
    }

    /// <summary>Planilla de pagos: lo pagado por cada medio.</summary>
    public async Task<IReadOnlyList<ReciboResumenDto>> PagosAsync(FiltroRecibosDto filtro, CancellationToken ct = default)
    {
        var consulta = contexto.PagosProveedor.AsNoTracking().Visibles(Modo);
        if (filtro.Desde is { } desde)
        {
            consulta = consulta.Where(p => p.Fecha >= desde);
        }

        if (filtro.Hasta is { } hasta)
        {
            consulta = consulta.Where(p => p.Fecha <= hasta);
        }

        if (!filtro.Anulados)
        {
            consulta = consulta.Where(p => !p.Anulado);
        }

        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            var proveedores = await contexto.Proveedores.IdsPorTextoAsync(filtro.Texto, ct);
            consulta = consulta.Where(p => proveedores.Contains(p.ProveedorId));
        }

        if (filtro.Numero is { } numero)
        {
            consulta = consulta.Where(p => p.Numero == numero);
        }

        var filas = await consulta.Include(p => p.Medios).Include(p => p.Aplicaciones).AsSplitQuery()
            .OrderByDescending(p => p.Fecha).ThenByDescending(p => p.RegistradoEn).ThenBy(p => p.Id).Take(1000).ToListAsync(ct);
        var ponderados = await PonderadosAsync(filas, ct);
        return filas.Select(p =>
        {
            decimal De(MedioPago medio) => p.Medios.Where(m => m.Medio == medio).Sum(m => m.Importe);
            return new ReciboResumenDto(p.Id, p.NumeroCompleto, p.Fecha, p.ProveedorCodigo, p.RazonSocial, p.Responsable, De(MedioPago.Efectivo), De(MedioPago.Dolares),
                0, De(MedioPago.Transferencia), De(MedioPago.Cheque), De(MedioPago.Retencion), p.Total, p.Descuento, p.Anulado, De(MedioPago.ChequePropio),
                p.Usuario, ponderados[p.Id]);
        }).ToList();
    }

    /// <summary>Los días ponderados de cada pago, con sus medios y aplicaciones ya cargados.</summary>
    private async Task<Dictionary<Guid, decimal?>> PonderadosAsync(IReadOnlyCollection<PagoProveedor> pagos, CancellationToken ct)
    {
        var compras = pagos.SelectMany(p => p.Aplicaciones).Select(a => a.CompraId).OfType<Guid>().Distinct().ToList();
        var vencimientos = await contexto.Compras.AsNoTracking().Where(c => compras.Contains(c.Id))
            .Select(c => new { c.Id, Vence = c.FechaVencimiento ?? c.Fecha }).ToDictionaryAsync(c => c.Id, c => c.Vence, ct);
        var iniciales = pagos.SelectMany(p => p.Aplicaciones).Select(a => a.SaldoInicialId).OfType<Guid>().Distinct().ToList();
        foreach (var s in await contexto.SaldosIniciales.AsNoTracking().Where(s => iniciales.Contains(s.Id)).ToListAsync(ct))
        {
            vencimientos[s.Id] = s.FechaVencimiento ?? s.Fecha;
        }

        return pagos.ToDictionary(p => p.Id, p => p.DiasPonderados(vencimientos));
    }

    /// <param name="proveedores">null: todos.</param>
    private async Task<List<Partida>> PartidasAsync(IReadOnlyCollection<Guid>? proveedores, CancellationToken ct)
    {
        var aplicado = contexto.AplicacionesPago.Where(a => !a.Pago!.Anulado);
        var compras = await contexto.Compras.AsNoTracking().Visibles(Modo)
            .Where(c => !c.Anulado && c.ImporteCuentaCorriente != 0 && (proveedores == null || proveedores.Contains(c.ProveedorId)))
            .Select(c => new
            {
                c.Id, c.ProveedorId, c.Tipo, c.Letra, c.PuntoVenta, c.Numero, c.Fecha, c.FechaVencimiento, c.ClaseComprobante,
                Total = c.ImporteCuentaCorriente,
                Pagado = aplicado.Where(a => a.CompraId == c.Id).Sum(a => (decimal?)(a.Importe + a.Descuento)) ?? 0,
            })
            .ToListAsync(ct);
        var pagos = await contexto.PagosProveedor.AsNoTracking().Visibles(Modo)
            .Where(p => !p.Anulado && p.ACuenta > 0 && (proveedores == null || proveedores.Contains(p.ProveedorId)))
            .Select(p => new
            {
                p.Id, p.ProveedorId, p.PuntoVenta, p.Numero, p.Fecha, p.ACuenta,
                Usado = aplicado.Where(a => a.PagoOrigenId == p.Id).Sum(a => (decimal?)a.Importe) ?? 0,
            })
            .ToListAsync(ct);
        var terceros = await contexto.Cheques.AsNoTracking().Visibles(Modo)
            .Where(c => c.Estado == EstadoCheque.Rechazado && c.ProveedorId != null && (proveedores == null || proveedores.Contains(c.ProveedorId.Value)))
            .Select(c => new
            {
                c.Id, ProveedorId = c.ProveedorId!.Value, c.Banco, c.Numero, Fecha = c.FechaRechazo!.Value, c.Importe,
                Pagado = aplicado.Where(a => a.ChequeId == c.Id).Sum(a => (decimal?)(a.Importe + a.Descuento)) ?? 0,
            })
            .ToListAsync(ct);
        var propios = await contexto.ChequesPropios.AsNoTracking().Visibles(Modo)
            .Where(c => c.Estado == EstadoChequePropio.Rechazado && c.ProveedorId != null && (proveedores == null || proveedores.Contains(c.ProveedorId.Value)))
            .Select(c => new
            {
                c.Id, ProveedorId = c.ProveedorId!.Value, c.Cuenta!.Nombre, c.Numero, Fecha = c.FechaRechazo ?? c.FechaCheque, c.Importe,
                Pagado = aplicado.Where(a => a.ChequePropioId == c.Id).Sum(a => (decimal?)(a.Importe + a.Descuento)) ?? 0,
            })
            .ToListAsync(ct);
        var iniciales = await contexto.SaldosIniciales.AsNoTracking().Visibles(Modo)
            .Where(s => s.ProveedorId != null && (proveedores == null || proveedores.Contains(s.ProveedorId.Value))).ToListAsync(ct);
        var pagadoInicial = iniciales.Count == 0 ? [] : await aplicado.Where(a => a.SaldoInicialId != null).GroupBy(a => a.SaldoInicialId!.Value)
            .Select(g => new { g.Key, Pagado = g.Sum(a => a.Importe + a.Descuento) }).ToDictionaryAsync(g => g.Key, g => g.Pagado, ct);
        return compras.Select(c => new Partida(Partida.DeComprobante, c.Id, c.ProveedorId, c.Tipo.Abreviatura(c.Letra), c.Tipo.Nombre(),
                $"{c.PuntoVenta:0000}-{c.Numero:00000000}", c.Fecha, c.Total > 0 ? c.FechaVencimiento ?? c.Fecha : null, c.Total, c.Pagado, c.ClaseComprobante))
            .Concat(pagos.Select(p => new Partida(Partida.DeRecibo, p.Id, p.ProveedorId, "OP", "Pago a cuenta", $"{p.PuntoVenta:0000}-{p.Numero:00000000}", p.Fecha, null, -p.ACuenta, p.Usado)))
            .Concat(terceros.Select(c => new Partida(Partida.DeCheque, c.Id, c.ProveedorId, "CHR", "Cheque rechazado", $"{c.Banco} {c.Numero}", c.Fecha, c.Fecha, c.Importe, c.Pagado)))
            .Concat(propios.Select(c => new Partida(Partida.DeChequePropio, c.Id, c.ProveedorId, "CHP", "Cheque propio rechazado", $"{c.Nombre} {c.Numero:00000000}", c.Fecha, c.Fecha, c.Importe, c.Pagado)))
            .Concat(ExtensionesTesoreria.Partidas(iniciales, pagadoInicial))
            .ToList();
    }

    private static Resultado<ReciboDto> Invalido(string campo, string mensaje) => Resultado<ReciboDto>.Invalido(campo, mensaje);
}
