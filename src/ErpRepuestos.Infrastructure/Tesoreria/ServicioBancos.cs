using ErpRepuestos.Contratos.Tesoreria;
using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Domain.Compras;
using ErpRepuestos.Domain.Comun;
using ErpRepuestos.Domain.Tesoreria;
using ErpRepuestos.Domain.Ventas;
using ErpRepuestos.Infrastructure.Auditoria;
using ErpRepuestos.Infrastructure.Comun;
using ErpRepuestos.Infrastructure.Persistencia;
using ErpRepuestos.Infrastructure.Ventas;
using Microsoft.EntityFrameworkCore;

namespace ErpRepuestos.Infrastructure.Tesoreria;

/// <summary>Cuentas bancarias, chequeras y cheques propios.</summary>
public sealed class ServicioBancos(ErpDbContext contexto, IUsuarioActual usuario, IModoActual modoActual, TimeProvider reloj)
{
    private DateOnly Hoy => DateOnly.FromDateTime(reloj.GetLocalNow().DateTime);

    private ModoTrabajo Modo => modoActual.Modo;

    // ---------- Cuentas ----------

    public async Task<IReadOnlyList<CuentaBancariaDto>> CuentasAsync(bool inactivas, CancellationToken ct = default) =>
        (await contexto.CuentasBancarias.AsNoTracking().Where(c => inactivas || c.Activo).OrderBy(c => c.Nombre).ToListAsync(ct)).Select(ADto).ToList();

    /// <param name="id">null: una nueva.</param>
    public async Task<Resultado<CuentaBancariaDto>> GuardarCuentaAsync(Guid? id, GuardarCuentaBancariaDto d, CancellationToken ct = default)
    {
        static Resultado<CuentaBancariaDto> Mal(string campo, string mensaje) => Resultado<CuentaBancariaDto>.Invalido(campo, mensaje);

        var cuenta = id is null ? new CuentaBancaria { Banco = "", Numero = "", Nombre = "" } : await contexto.CuentasBancarias.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (cuenta is null)
        {
            return Resultado<CuentaBancariaDto>.NoEncontrado();
        }

        if (LectorPagos.Texto(d.Banco, 100) is not { } banco || LectorPagos.Texto(d.Numero, 50) is not { } numero)
        {
            return Mal("banco", "Cargá el banco y el número de cuenta.");
        }

        if (!Enum.TryParse<Moneda>(d.Moneda, out var moneda) || !Enum.IsDefined(moneda))
        {
            return Mal("moneda", "La moneda tiene que ser Pesos o Dolares.");
        }

        var nombre = LectorPagos.Texto(d.Nombre, 100) ?? LectorPagos.Texto($"{banco} {numero}", 100)!;
        if (await contexto.CuentasBancarias.AnyAsync(c => c.Id != cuenta.Id && EF.Functions.ILike(c.Nombre, Busqueda.Escapar(nombre), "\\"), ct))
        {
            return Mal("nombre", $"Ya hay una cuenta con el nombre \"{nombre}\".");
        }

        if (id is not null && cuenta.Moneda != moneda && await TieneMovimientosAsync(cuenta.Id, ct))
        {
            return Mal("moneda", "La cuenta ya tiene movimientos: no se puede cambiar la moneda.");
        }

        cuenta.Banco = banco;
        cuenta.Sucursal = LectorPagos.Texto(d.Sucursal, 100);
        cuenta.Numero = numero;
        cuenta.Nombre = nombre;
        cuenta.Cbu = LectorPagos.Texto(d.Cbu, 50);
        cuenta.Moneda = moneda;
        cuenta.CuentaContable = LectorPagos.Texto(d.CuentaContable, 100);
        cuenta.EmiteCheques = d.EmiteCheques;
        PonerActivo(cuenta, d.Activa);
        if (id is null)
        {
            contexto.CuentasBancarias.Add(cuenta);
        }

        await contexto.SaveChangesAsync(ct);
        return Resultado<CuentaBancariaDto>.Ok(ADto(cuenta));
    }

    private async Task<bool> TieneMovimientosAsync(Guid id, CancellationToken ct) =>
        await contexto.MovimientosFondos.AnyAsync(m => m.CuentaBancariaId == id, ct) || await contexto.ChequesPropios.AnyAsync(c => c.CuentaBancariaId == id, ct)
        || await contexto.Cheques.AnyAsync(c => c.CuentaBancariaId == id, ct) || await contexto.Set<PagoRecibo>().AnyAsync(p => p.CuentaBancariaId == id, ct)
        || await contexto.Set<MedioPagoProveedor>().AnyAsync(p => p.CuentaBancariaId == id, ct)
        || await contexto.Set<PagoComprobante>().AnyAsync(p => p.CuentaBancariaId == id, ct);

    // ---------- Chequeras ----------

    public async Task<IReadOnlyList<ChequeraDto>> ChequerasAsync(bool inactivas, CancellationToken ct = default)
    {
        var chequeras = await contexto.Chequeras.AsNoTracking().Include(c => c.Cuenta).Where(c => inactivas || c.Activo).OrderBy(c => c.Cuenta!.Nombre).ThenBy(c => c.Desde).ToListAsync(ct);
        var cuentas = chequeras.Select(c => c.CuentaBancariaId).Distinct().ToList();
        var usados = (await contexto.ChequesPropios.AsNoTracking().Where(c => cuentas.Contains(c.CuentaBancariaId)).Select(c => new { c.CuentaBancariaId, c.Numero }).ToListAsync(ct))
            .ToLookup(c => c.CuentaBancariaId, c => c.Numero);
        return chequeras.Select(c =>
        {
            var propios = usados[c.CuentaBancariaId].Where(n => n >= c.Desde && n <= c.Hasta).ToHashSet();
            var proximo = c.Desde;
            while (propios.Contains(proximo))
            {
                proximo++;
            }

            return new ChequeraDto(c.Id, c.CuentaBancariaId, c.Cuenta!.Nombre, c.Numero, c.Desde, c.Hasta, c.Cantidad, c.Cantidad - propios.Count,
                proximo > c.Hasta ? null : proximo, c.Electronica, c.Activo);
        }).ToList();
    }

    public async Task<Resultado<ChequeraDto>> GuardarChequeraAsync(Guid? id, GuardarChequeraDto d, CancellationToken ct = default)
    {
        static Resultado<ChequeraDto> Mal(string campo, string mensaje) => Resultado<ChequeraDto>.Invalido(campo, mensaje);

        var chequera = id is null ? new Chequera { Numero = "" } : await contexto.Chequeras.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (chequera is null)
        {
            return Resultado<ChequeraDto>.NoEncontrado();
        }

        if (!await contexto.CuentasBancarias.AnyAsync(c => c.Id == d.CuentaId && c.EmiteCheques, ct))
        {
            return Mal("cuentaId", "Elegí una cuenta que emita cheques.");
        }

        if (LectorPagos.Texto(d.Numero, 50) is not { } numero)
        {
            return Mal("numero", "Cargá el número de chequera.");
        }

        if (d.Desde < 1 || d.Hasta < d.Desde || d.Hasta - d.Desde >= 10_000)
        {
            return Mal("hasta", "El rango va del primer al último cheque, hasta 10.000.");
        }

        if (await contexto.Chequeras.AnyAsync(c => c.Id != chequera.Id && c.CuentaBancariaId == d.CuentaId && c.Desde <= d.Hasta && c.Hasta >= d.Desde, ct))
        {
            return Mal("desde", "Esos números ya están en otra chequera de la cuenta.");
        }

        chequera.CuentaBancariaId = d.CuentaId;
        chequera.Numero = numero;
        chequera.Desde = d.Desde;
        chequera.Hasta = d.Hasta;
        chequera.Electronica = d.Electronica;
        PonerActivo(chequera, d.Activa);
        if (id is null)
        {
            contexto.Chequeras.Add(chequera);
        }

        await contexto.SaveChangesAsync(ct);
        return Resultado<ChequeraDto>.Ok((await ChequerasAsync(true, ct)).Single(c => c.Id == chequera.Id));
    }

    // ---------- Cheques propios ----------

    public async Task<IReadOnlyList<ChequePropioDto>> PropiosAsync(FiltroChequesPropiosDto f, CancellationToken ct = default)
    {
        var estados = new List<EstadoChequePropio> { f.Historicos ? EstadoChequePropio.Debitado : EstadoChequePropio.Pendiente };
        if (f.Rechazados)
        {
            estados.Add(EstadoChequePropio.Rechazado);
        }

        if (f.Anulados)
        {
            estados.Add(EstadoChequePropio.Anulado);
        }

        var consulta = Visibles().AsNoTracking().Where(c => estados.Contains(c.Estado));
        if (f.NumeroDesde is { } nd)
        {
            consulta = consulta.Where(c => c.Numero >= nd);
        }

        if (f.NumeroHasta is { } nh)
        {
            consulta = consulta.Where(c => c.Numero <= nh);
        }

        if (f.CuentaId is { } cuenta)
        {
            consulta = consulta.Where(c => c.CuentaBancariaId == cuenta);
        }

        if (!string.IsNullOrWhiteSpace(f.Destinatario))
        {
            var patron = Busqueda.Contiene(f.Destinatario);
            consulta = consulta.Where(c => EF.Functions.ILike(c.Destinatario, patron, "\\"));
        }

        if (f.Electronico is { } electronico)
        {
            consulta = consulta.Where(c => c.Electronico == electronico);
        }

        if (f.Desde is { } desde)
        {
            consulta = f.PorFecha == "Cheque" ? consulta.Where(c => c.FechaCheque >= desde) : consulta.Where(c => c.FechaEmision >= desde);
        }

        if (f.Hasta is { } hasta)
        {
            consulta = f.PorFecha == "Cheque" ? consulta.Where(c => c.FechaCheque <= hasta) : consulta.Where(c => c.FechaEmision <= hasta);
        }

        return (await consulta.Include(c => c.Cuenta).OrderBy(c => c.FechaCheque).ThenBy(c => c.Numero).Take(2000).ToListAsync(ct)).Select(ADto).ToList();
    }

    public async Task<Resultado<ChequePropioDto>> EmitirAsync(NuevoChequePropioDto d, CancellationToken ct = default)
    {
        if (Modo == ModoTrabajo.Gris)
        {
            return Mal("modo", "En modo gris no se emiten cheques: solo se consulta.");
        }

        if (LectorPagos.Texto(d.Destinatario, 200) is not { } destinatario)
        {
            return Mal("destinatario", "Cargá a quién se le da el cheque.");
        }

        var (cheque, error) = await PrepararAsync(d.CuentaId, d.Numero, d.Importe, d.FechaEmision ?? Hoy, d.FechaCheque, destinatario, d.Electronico,
            Modo == ModoTrabajo.Negro ? Circuito.Negro : Circuito.Blanco, ct);
        if (error is not null)
        {
            return Mal("numero", error);
        }

        cheque!.Observaciones = LectorPagos.Texto(d.Observaciones, 1000);
        contexto.ChequesPropios.Add(cheque);
        await contexto.SaveChangesAsync(ct);
        return Resultado<ChequePropioDto>.Ok(ADto(cheque));
    }

    /// <summary>Controla y arma un cheque propio, sin guardarlo: también lo usan los pagos a proveedores.</summary>
    internal async Task<(ChequePropio? Cheque, string? Error)> PrepararAsync(Guid cuentaId, long numero, decimal importe, DateOnly emision, DateOnly fecha,
        string destinatario, bool electronico, Circuito circuito, CancellationToken ct)
    {
        var cuenta = await contexto.CuentasBancarias.FirstOrDefaultAsync(c => c.Id == cuentaId && c.Activo && c.EmiteCheques, ct);
        if (cuenta is null)
        {
            return (null, "Elegí la cuenta de la que sale el cheque.");
        }

        if (importe <= 0 || decimal.Round(importe, 2) != importe)
        {
            return (null, "El importe del cheque tiene que ser mayor a cero, con hasta 2 decimales.");
        }

        if (fecha < emision)
        {
            return (null, "La fecha del cheque no puede ser anterior a la de emisión.");
        }

        if (numero < 1)
        {
            return (null, "Cargá el número del cheque.");
        }

        if (await contexto.ChequesPropios.AnyAsync(c => c.CuentaBancariaId == cuentaId && c.Numero == numero, ct))
        {
            return (null, $"El cheque {numero:00000000} de {cuenta.Nombre} ya se usó.");
        }

        var chequeras = await contexto.Chequeras.AsNoTracking().Where(c => c.CuentaBancariaId == cuentaId && c.Activo).ToListAsync(ct);
        if (chequeras.Count > 0 && !chequeras.Any(c => numero >= c.Desde && numero <= c.Hasta))
        {
            return (null, $"El cheque {numero:00000000} no está en ninguna chequera de {cuenta.Nombre}.");
        }

        return (new ChequePropio
        {
            Circuito = circuito,
            CuentaBancariaId = cuentaId,
            Cuenta = cuenta,
            Numero = numero,
            Importe = importe,
            FechaEmision = emision,
            FechaCheque = fecha,
            Destinatario = destinatario,
            Electronico = electronico,
            Usuario = usuario.Nombre,
        }, null);
    }

    /// <summary>El banco lo pagó: sale de la cuenta.</summary>
    public Task<Resultado<ChequePropioDto>> DebitarAsync(Guid id, DateOnly? fecha, CancellationToken ct = default) => CambiarAsync(id, c =>
    {
        var dia = fecha ?? Hoy;
        if (c.Estado != EstadoChequePropio.Pendiente)
        {
            return "Solo se debita un cheque pendiente.";
        }

        if (dia < c.FechaCheque || dia > Hoy)
        {
            return $"El débito va entre la fecha del cheque ({c.FechaCheque:dd/MM/yyyy}) y hoy.";
        }

        c.Estado = EstadoChequePropio.Debitado;
        c.FechaDebito = dia;
        return null;
    }, ct);

    /// <summary>Deshace un débito o un rechazo cargado por error.</summary>
    public Task<Resultado<ChequePropioDto>> VolverAPendienteAsync(Guid id, CancellationToken ct = default) => CambiarAsync(id, async c =>
    {
        if (c.Estado is not (EstadoChequePropio.Debitado or EstadoChequePropio.Rechazado))
        {
            return "El cheque no está debitado ni rechazado.";
        }

        if (await contexto.AplicacionesPago.AnyAsync(a => a.ChequePropioId == id && !a.Pago!.Anulado, ct))
        {
            return "El rechazo ya se le pagó al proveedor: anulá primero ese pago.";
        }

        c.Estado = EstadoChequePropio.Pendiente;
        c.FechaDebito = null;
        c.FechaRechazo = null;
        c.MotivoBaja = null;
        return null;
    }, ct);

    /// <param name="rechazo">true: el banco no lo pagó. false: se anula.</param>
    public Task<Resultado<ChequePropioDto>> DarDeBajaAsync(Guid id, bool rechazo, string? motivo, CancellationToken ct = default) => CambiarAsync(id, c =>
    {
        if (c.Estado != EstadoChequePropio.Pendiente)
        {
            return "Solo se anula o rechaza un cheque pendiente.";
        }

        if (string.IsNullOrWhiteSpace(motivo))
        {
            return "Cargá el motivo.";
        }

        if (!rechazo && c.PagoId is not null)
        {
            return "Salió con un pago a un proveedor: anulá ese pago.";
        }

        c.Estado = rechazo ? EstadoChequePropio.Rechazado : EstadoChequePropio.Anulado;
        c.MotivoBaja = LectorPagos.Texto(motivo, 300);
        c.FechaRechazo = rechazo ? Hoy : null;
        return null;
    }, ct);

    private Task<Resultado<ChequePropioDto>> CambiarAsync(Guid id, Func<ChequePropio, string?> cambio, CancellationToken ct) =>
        CambiarAsync(id, c => Task.FromResult(cambio(c)), ct);

    private async Task<Resultado<ChequePropioDto>> CambiarAsync(Guid id, Func<ChequePropio, Task<string?>> cambio, CancellationToken ct)
    {
        await using var transaccion = await contexto.Database.BeginTransactionAsync(ct);
        await contexto.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM cheques_propios WHERE id = {id} FOR UPDATE", ct);
        var cheque = await Visibles().Include(c => c.Cuenta).FirstOrDefaultAsync(c => c.Id == id, ct);
        if (cheque is null)
        {
            return Resultado<ChequePropioDto>.NoEncontrado();
        }

        if ((Modo == ModoTrabajo.Gris ? "En modo gris solo se consulta." : await cambio(cheque)) is { } error)
        {
            return Mal("id", error);
        }

        await contexto.SaveChangesAsync(ct);
        await transaccion.CommitAsync(ct);
        return Resultado<ChequePropioDto>.Ok(ADto(cheque));
    }

    private IQueryable<ChequePropio> Visibles() => contexto.ChequesPropios.Visibles(Modo);

    private static void PonerActivo(Entidad entidad, bool activo)
    {
        if (activo)
        {
            entidad.Reactivar();
        }
        else
        {
            entidad.DarDeBaja();
        }
    }

    private static Resultado<ChequePropioDto> Mal(string campo, string mensaje) => Resultado<ChequePropioDto>.Invalido(campo, mensaje);

    private static CuentaBancariaDto ADto(CuentaBancaria c) => new(c.Id, c.Nombre, c.Banco, c.Sucursal, c.Numero, c.Cbu, c.Moneda.ToString(), c.CuentaContable,
        c.EmiteCheques, c.Activo);

    private static ChequePropioDto ADto(ChequePropio c) => new(c.Id, c.Estado.ToString(), c.CuentaBancariaId, c.Cuenta!.Nombre, c.Cuenta.Banco, c.Numero.ToString("00000000"),
        c.Importe, c.FechaEmision, c.FechaCheque, c.FechaDebito, c.Destinatario, c.Electronico, c.Observaciones, c.MotivoBaja, c.PagoId is not null);
}
