using ErpRepuestos.Contratos.Tesoreria;
using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Domain.Compras;
using ErpRepuestos.Domain.Tesoreria;
using ErpRepuestos.Domain.Ventas;
using ErpRepuestos.Infrastructure.Auditoria;
using ErpRepuestos.Infrastructure.Compras;
using ErpRepuestos.Infrastructure.Comun;
using ErpRepuestos.Infrastructure.Persistencia;
using ErpRepuestos.Infrastructure.Ventas;
using Microsoft.EntityFrameworkCore;

namespace ErpRepuestos.Infrastructure.Tesoreria;

/// <summary>
/// Movimientos de la caja o de una cuenta bancaria, con saldo. Junta lo que dejaron los cobros, los cheques y lo que se
/// carga a mano. Cada circuito ve lo suyo; en gris se ve todo, que es el saldo real.
/// </summary>
public sealed class ServicioMovimientosFondos(ErpDbContext contexto, IUsuarioActual usuario, IModoActual modoActual, TimeProvider reloj)
{
    private DateOnly Hoy => DateOnly.FromDateTime(reloj.GetLocalNow().DateTime);

    private ModoTrabajo Modo => modoActual.Modo;

    /// <param name="cuentaId">null: la caja.</param>
    public async Task<MovimientosFondosDto> ListarAsync(Guid? cuentaId, DateOnly? desde, DateOnly? hasta, CancellationToken ct = default)
    {
        var todos = await CargarAsync(cuentaId, ct);
        var ordenados = todos.OrderBy(m => m.Fecha).ThenBy(m => m.Orden).ToList();
        var anteriores = ordenados.Where(m => desde is { } d && m.Fecha < d).ToList();
        var (saldo, dolares) = (anteriores.Sum(m => m.Importe), anteriores.Sum(m => m.Dolares));
        var (inicial, inicialDolares) = (saldo, dolares);
        var filas = new List<MovimientoFondosDto>();
        foreach (var m in ordenados.Where(m => (desde is null || m.Fecha >= desde) && (hasta is null || m.Fecha <= hasta)))
        {
            saldo += m.Importe;
            dolares += m.Dolares;
            filas.Add(new MovimientoFondosDto(m.Id, m.Fecha, m.Concepto, m.Detalle, m.Titular, Math.Max(m.Importe, 0), Math.Max(-m.Importe, 0), saldo, m.Dolares, dolares));
        }

        return new MovimientosFondosDto(inicial, inicialDolares, filas, saldo, dolares);
    }

    public async Task<Resultado<MovimientosFondosDto>> CargarManualAsync(NuevoMovimientoFondosDto d, CancellationToken ct = default)
    {
        static Resultado<MovimientosFondosDto> Mal(string campo, string mensaje) => Resultado<MovimientosFondosDto>.Invalido(campo, mensaje);

        if (Modo == ModoTrabajo.Gris)
        {
            return Mal("modo", "En modo gris no se cargan movimientos: solo se consulta.");
        }

        if (d.Importe <= 0 || decimal.Round(d.Importe, 2) != d.Importe)
        {
            return Mal("importe", "El importe tiene que ser mayor a cero, con hasta 2 decimales.");
        }

        var fecha = d.Fecha ?? Hoy;
        if (fecha > Hoy)
        {
            return Mal("fecha", "La fecha no puede ser futura.");
        }

        if (!Enum.TryParse<Moneda>(d.Moneda, out var moneda) || !Enum.IsDefined(moneda))
        {
            return Mal("moneda", "La moneda tiene que ser Pesos o Dolares.");
        }

        var cuenta = d.CuentaId is null ? null : await contexto.CuentasBancarias.AsNoTracking().FirstOrDefaultAsync(c => c.Id == d.CuentaId && c.Activo, ct);
        var esPase = d.Tipo is "Deposito" or "Extraccion";
        if (cuenta is null && (esPase || d.CuentaId is not null))
        {
            return Mal("cuentaId", "Elegí la cuenta bancaria.");
        }

        if (cuenta is not null)
        {
            moneda = cuenta.Moneda;
        }

        var concepto = LectorPagos.Texto(d.Concepto, 100);
        MovimientoFondos Nuevo(Guid? cuentaId, int signo, string texto) => new()
        {
            Circuito = Modo == ModoTrabajo.Negro ? Circuito.Negro : Circuito.Blanco,
            CuentaBancariaId = cuentaId,
            Fecha = fecha,
            RegistradoEn = reloj.GetUtcNow(),
            Usuario = usuario.Nombre,
            Concepto = texto,
            Detalle = LectorPagos.Texto(d.Detalle, 300),
            Moneda = moneda,
            Importe = signo * d.Importe,
        };

        switch (d.Tipo)
        {
            case "Ingreso" or "Egreso" when concepto is null:
                return Mal("concepto", "Cargá el concepto, ej. Gastos varios.");
            case "Ingreso" or "Egreso":
                contexto.MovimientosFondos.Add(Nuevo(cuenta?.Id, d.Tipo == "Ingreso" ? 1 : -1, concepto));
                break;
            case "Deposito" or "Extraccion":
                var alBanco = d.Tipo == "Deposito" ? 1 : -1;
                var banco = Nuevo(cuenta!.Id, alBanco, concepto ?? (alBanco > 0 ? "Depósito de efectivo" : "Extracción"));
                var caja = Nuevo(null, -alBanco, concepto ?? (alBanco > 0 ? $"Depósito en {cuenta.Nombre}" : $"Extracción de {cuenta.Nombre}"));
                (banco.ContrapartidaId, caja.ContrapartidaId) = (caja.Id, banco.Id);
                contexto.MovimientosFondos.AddRange(banco, caja);
                break;
            default:
                return Mal("tipo", "El tipo tiene que ser Ingreso, Egreso, Deposito o Extraccion.");
        }

        await contexto.SaveChangesAsync(ct);
        return Resultado<MovimientosFondosDto>.Ok(await ListarAsync(d.CuentaId, fecha, fecha, ct));
    }

    /// <summary>Las cuentas que toca un movimiento cargado a mano (null: la caja). Vacío si no existe.</summary>
    public async Task<IReadOnlyList<Guid?>> CuentasDeAsync(Guid id, CancellationToken ct = default) =>
        await Manuales().Where(m => m.Id == id || m.ContrapartidaId == id).Select(m => m.CuentaBancariaId).ToListAsync(ct);

    /// <summary>Anula un movimiento cargado a mano (y su otra mitad, si es un depósito o una extracción).</summary>
    public async Task<Resultado<bool>> AnularAsync(Guid id, CancellationToken ct = default)
    {
        var movimientos = await Manuales().Where(m => m.Id == id || m.ContrapartidaId == id).ToListAsync(ct);
        if (movimientos.Count == 0)
        {
            return Resultado<bool>.NoEncontrado();
        }

        if (Modo == ModoTrabajo.Gris)
        {
            return Resultado<bool>.Invalido("modo", "En modo gris no se anula: solo se consulta.");
        }

        movimientos.ForEach(m => m.Anulado = true);
        await contexto.SaveChangesAsync(ct);
        return Resultado<bool>.Ok(true);
    }

    private IQueryable<MovimientoFondos> Manuales()
    {
        var vigentes = contexto.MovimientosFondos.Where(m => !m.Anulado);
        return Modo switch
        {
            ModoTrabajo.Blanco => vigentes.Where(m => m.Circuito == Circuito.Blanco),
            ModoTrabajo.Negro => vigentes.Where(m => m.Circuito == Circuito.Negro),
            _ => vigentes,
        };
    }

    private async Task<List<Fila>> CargarAsync(Guid? cuentaId, CancellationToken ct)
    {
        var filas = new List<Fila>();
        var esCaja = cuentaId is null;

        // Cobrado en las facturas de contado (una nota de crédito devuelve: viene en negativo).
        filas.AddRange((await (from c in contexto.Comprobantes.AsNoTracking().Visibles(Modo)
                               from p in c.Pagos
                               where esCaja ? p.Medio == MedioPago.Efectivo || p.Medio == MedioPago.Dolares : p.CuentaBancariaId == cuentaId
                               select new { c.Fecha, c.RegistradoEn, c.Tipo, c.Letra, c.PuntoVenta, c.Numero, c.RazonSocial, p.Medio, p.Importe, p.MontoDolares, Referencia = p.Numero })
                .ToListAsync(ct))
            .Select(x => new Fila(null, x.Fecha, x.RegistradoEn, x.Importe < 0 ? "Devolución" : "Venta de contado",
                Con(Comprobante.FormatoNumero(x.Tipo, x.Letra, x.PuntoVenta, x.Numero), esCaja ? null : x.Referencia), x.RazonSocial,
                x.Medio == MedioPago.Dolares ? 0 : x.Importe, x.Medio == MedioPago.Dolares ? x.MontoDolares ?? 0 : 0)));

        filas.AddRange((await (from r in contexto.Recibos.AsNoTracking().Visibles(Modo).Where(r => !r.Anulado)
                               from p in r.Pagos
                               where esCaja ? p.Medio == MedioPago.Efectivo || p.Medio == MedioPago.Dolares : p.CuentaBancariaId == cuentaId
                               select new { r.Fecha, r.RegistradoEn, r.PuntoVenta, r.Numero, r.RazonSocial, p.Medio, p.Importe, p.MontoDolares, Referencia = p.Numero })
                .ToListAsync(ct))
            .Select(x => new Fila(null, x.Fecha, x.RegistradoEn, "Cobranza", Con(Recibo.FormatoNumero(x.PuntoVenta, x.Numero), esCaja ? null : x.Referencia), x.RazonSocial,
                x.Medio == MedioPago.Dolares ? 0 : x.Importe, x.Medio == MedioPago.Dolares ? x.MontoDolares ?? 0 : 0)));

        filas.AddRange((await (from o in contexto.PagosProveedor.AsNoTracking().Visibles(Modo).Where(o => !o.Anulado)
                               from p in o.Medios
                               where esCaja ? p.Medio == MedioPago.Efectivo || p.Medio == MedioPago.Dolares : p.CuentaBancariaId == cuentaId && p.Medio == MedioPago.Transferencia
                               select new { o.Fecha, o.RegistradoEn, o.PuntoVenta, o.Numero, o.RazonSocial, p.Medio, p.Importe, p.MontoDolares, Referencia = p.Numero })
                .ToListAsync(ct))
            .Select(x => new Fila(null, x.Fecha, x.RegistradoEn, "Pago a proveedor", Con(PagoProveedor.FormatoNumero(x.PuntoVenta, x.Numero), esCaja ? null : x.Referencia), x.RazonSocial,
                x.Medio == MedioPago.Dolares ? 0 : -x.Importe, x.Medio == MedioPago.Dolares ? -x.MontoDolares ?? 0 : 0)));

        filas.AddRange((await Manuales().AsNoTracking().Where(m => m.CuentaBancariaId == cuentaId).ToListAsync(ct))
            .Select(m => new Fila(m.Id, m.Fecha, m.RegistradoEn, m.Concepto, m.Detalle, null, esCaja && m.Moneda == Moneda.Dolares ? 0 : m.Importe,
                esCaja && m.Moneda == Moneda.Dolares ? m.Importe : 0)));

        if (esCaja)
        {
            return filas;
        }

        foreach (var c in await contexto.Cheques.AsNoTracking().Visibles(Modo).Where(c => c.CuentaBancariaId == cuentaId).ToListAsync(ct))
        {
            filas.Add(new Fila(null, c.FechaEgreso!.Value, Comienzo(c.FechaEgreso.Value), "Depósito de cheque", $"{c.Banco} {c.Numero}", c.RazonSocial, c.Importe, 0));
            if (c.FechaRechazo is { } rechazo)
            {
                filas.Add(new Fila(null, rechazo, Comienzo(rechazo), "Cheque rechazado", $"{c.Banco} {c.Numero}", c.RazonSocial, -c.Importe, 0));
            }
        }

        var propios = await contexto.ChequesPropios.AsNoTracking().Where(c => c.CuentaBancariaId == cuentaId && c.Estado == EstadoChequePropio.Debitado).ToListAsync(ct);
        filas.AddRange(propios.Where(c => Modo == ModoTrabajo.Gris || (c.Circuito == Circuito.Negro) == (Modo == ModoTrabajo.Negro))
            .Select(c => new Fila(null, c.FechaDebito!.Value, Comienzo(c.FechaDebito.Value), "Cheque propio debitado", c.Numero.ToString("00000000"), c.Destinatario, -c.Importe, 0)));
        return filas;
    }

    private static string Con(string numero, string? referencia) => referencia is null ? numero : $"{numero} · op. {referencia}";

    private static DateTimeOffset Comienzo(DateOnly dia) => new(dia.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

    private sealed record Fila(Guid? Id, DateOnly Fecha, DateTimeOffset Orden, string Concepto, string? Detalle, string? Titular, decimal Importe, decimal Dolares);
}
