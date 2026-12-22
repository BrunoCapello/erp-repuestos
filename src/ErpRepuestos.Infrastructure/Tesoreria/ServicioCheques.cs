using ErpRepuestos.Contratos.Tesoreria;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Domain.Tesoreria;
using ErpRepuestos.Domain.Ventas;
using ErpRepuestos.Infrastructure.Comun;
using ErpRepuestos.Infrastructure.Persistencia;
using ErpRepuestos.Infrastructure.Ventas;
using Microsoft.EntityFrameworkCore;

namespace ErpRepuestos.Infrastructure.Tesoreria;

/// <summary>Cheques de terceros: la cartera, los depósitos y los rechazos.</summary>
public sealed class ServicioCheques(ErpDbContext contexto, IModoActual modoActual, TimeProvider reloj)
{
    private DateOnly Hoy => DateOnly.FromDateTime(reloj.GetLocalNow().DateTime);

    private ModoTrabajo Modo => modoActual.Modo;

    public async Task<IReadOnlyList<ChequeDto>> ListarAsync(FiltroChequesDto f, CancellationToken ct = default)
    {
        var consulta = contexto.Cheques.AsNoTracking().Visibles(Modo);
        if (Enum.TryParse<EstadoCheque>(f.Estado, out var estado))
        {
            consulta = consulta.Where(c => c.Estado == estado);
        }

        if (!string.IsNullOrWhiteSpace(f.Numero))
        {
            var patron = Busqueda.Contiene(f.Numero);
            consulta = consulta.Where(c => EF.Functions.ILike(c.Numero, patron, "\\"));
        }

        if (!string.IsNullOrWhiteSpace(f.Cuenta))
        {
            var patron = Busqueda.Contiene(f.Cuenta);
            consulta = consulta.Where(c => EF.Functions.ILike(c.NumeroCuenta!, patron, "\\"));
        }

        if (!string.IsNullOrWhiteSpace(f.Banco))
        {
            var patron = Busqueda.Contiene(f.Banco);
            consulta = consulta.Where(c => EF.Functions.ILike(c.Banco, patron, "\\"));
        }

        if (!string.IsNullOrWhiteSpace(f.Cliente))
        {
            var texto = f.Cliente.Trim();
            var patron = Busqueda.Contiene(texto);
            consulta = consulta.Where(c => c.ClienteCodigo == texto || EF.Functions.ILike(c.RazonSocial, patron, "\\"));
        }

        if (!string.IsNullOrWhiteSpace(f.Destino))
        {
            var patron = Busqueda.Contiene(f.Destino);
            consulta = consulta.Where(c => EF.Functions.ILike(c.Destino!, patron, "\\"));
        }

        if (f.Diferido is { } diferido)
        {
            consulta = consulta.Where(c => c.FechaCheque > c.FechaIngreso == diferido);
        }

        if (f.Electronico is { } electronico)
        {
            consulta = consulta.Where(c => c.Electronico == electronico);
        }

        var desde = f.Desde ?? DateOnly.MinValue;
        var hasta = f.Hasta ?? DateOnly.MaxValue;
        if (f.Desde is not null || f.Hasta is not null)
        {
            consulta = f.PorFecha switch
            {
                "Ingreso" => consulta.Where(c => c.FechaIngreso >= desde && c.FechaIngreso <= hasta),
                "Clearing" => consulta.Where(c => c.FechaClearing >= desde && c.FechaClearing <= hasta),
                "Egreso" => consulta.Where(c => c.FechaEgreso >= desde && c.FechaEgreso <= hasta),
                "Rechazo" => consulta.Where(c => c.FechaRechazo >= desde && c.FechaRechazo <= hasta),
                _ => consulta.Where(c => c.FechaCheque >= desde && c.FechaCheque <= hasta),
            };
        }

        return await ADtosAsync(consulta.OrderBy(c => c.FechaCheque).ThenBy(c => c.Numero).Take(2000), ct);
    }

    /// <summary>Carga inicial de la cartera: no baja la deuda del cliente.</summary>
    public async Task<Resultado<ChequeDto>> IngresarAsync(NuevoChequeDto datos, CancellationToken ct = default)
    {
        if (Modo == ModoTrabajo.Gris)
        {
            return Invalido("modo", "En modo gris no se cargan cheques: solo se consulta.");
        }

        var cliente = await contexto.Clientes.AsNoTracking().FirstOrDefaultAsync(c => c.Id == datos.ClienteId, ct);
        if (cliente is null)
        {
            return Invalido("clienteId", "Elegí el cliente que lo entregó.");
        }

        if (datos.Importe <= 0 || decimal.Round(datos.Importe, 2) != datos.Importe)
        {
            return Invalido("importe", "El importe tiene que ser mayor a cero, con hasta 2 decimales.");
        }

        var cheque = new Cheque
        {
            Circuito = Modo == ModoTrabajo.Negro ? Circuito.Negro : Circuito.Blanco,
            Banco = "",
            Numero = "",
            Importe = datos.Importe,
            FechaIngreso = datos.FechaIngreso ?? Hoy,
            ClienteId = cliente.Id,
            ClienteCodigo = cliente.Codigo,
            RazonSocial = cliente.RazonSocial,
        };
        if (Aplicar(cheque, datos.Cheque) is { } error)
        {
            return error;
        }

        contexto.Cheques.Add(cheque);
        return await GuardarAsync(cheque.Id, ct);
    }

    public Task<Resultado<ChequeDto>> ModificarAsync(Guid id, GuardarChequeDto datos, CancellationToken ct = default) => CambiarAsync(id, cheque =>
        cheque.Estado != EstadoCheque.EnCartera
            ? Task.FromResult<Resultado<ChequeDto>?>(Invalido("id", "Solo se modifican los cheques en cartera."))
            : Task.FromResult(Aplicar(cheque, datos)), ct);

    /// <summary>Todos o ninguno.</summary>
    public async Task<Resultado<IReadOnlyList<ChequeDto>>> DepositarAsync(DepositarChequesDto datos, CancellationToken ct = default)
    {
        static Resultado<IReadOnlyList<ChequeDto>> Mal(string campo, string mensaje) => Resultado<IReadOnlyList<ChequeDto>>.Invalido(campo, mensaje);

        if (Modo == ModoTrabajo.Gris)
        {
            return Mal("modo", "En modo gris no se deposita: solo se consulta.");
        }

        var cuenta = await contexto.CuentasBancarias.AsNoTracking().FirstOrDefaultAsync(c => c.Id == datos.CuentaId && c.Activo, ct);
        if (cuenta is null)
        {
            return Mal("cuentaId", "Elegí la cuenta donde se depositan.");
        }

        if (cuenta.Moneda != Moneda.Pesos)
        {
            return Mal("cuentaId", "Los cheques se depositan en una cuenta en pesos.");
        }

        var ids = (datos.Cheques ?? []).Distinct().ToList();
        if (ids.Count == 0)
        {
            return Mal("cheques", "Marcá los cheques que se depositan.");
        }

        var fecha = datos.Fecha ?? Hoy;
        await using var transaccion = await contexto.Database.BeginTransactionAsync(ct);
        await BloquearAsync(ids, ct);
        var cheques = await contexto.Cheques.Visibles(Modo).Where(c => ids.Contains(c.Id)).ToListAsync(ct);
        if (cheques.Count != ids.Count || cheques.Any(c => c.Estado != EstadoCheque.EnCartera))
        {
            return Mal("cheques", "Uno de los cheques ya no está en cartera. Actualizá la lista.");
        }

        if (cheques.FirstOrDefault(c => c.FechaCheque > fecha) is { } futuro)
        {
            return Mal("cheques", $"El cheque {futuro.Numero} recién se puede depositar el {futuro.FechaCheque:dd/MM/yyyy}.");
        }

        foreach (var c in cheques)
        {
            c.Estado = EstadoCheque.Depositado;
            c.CuentaBancariaId = cuenta.Id;
            c.FechaEgreso = fecha;
            c.Destino = cuenta.Nombre;
        }

        await contexto.SaveChangesAsync(ct);
        await transaccion.CommitAsync(ct);
        return Resultado<IReadOnlyList<ChequeDto>>.Ok(await ADtosAsync(contexto.Cheques.AsNoTracking().Where(c => ids.Contains(c.Id)), ct));
    }

    /// <summary>Deshace un depósito mal cargado.</summary>
    public Task<Resultado<ChequeDto>> VolverACarteraAsync(Guid id, CancellationToken ct = default) => CambiarAsync(id, cheque =>
    {
        if (cheque.Estado != EstadoCheque.Depositado)
        {
            return Task.FromResult<Resultado<ChequeDto>?>(Invalido("id", "Solo vuelve a la cartera un cheque depositado."));
        }

        cheque.Estado = EstadoCheque.EnCartera;
        cheque.CuentaBancariaId = null;
        cheque.FechaEgreso = null;
        cheque.Destino = null;
        return Task.FromResult<Resultado<ChequeDto>?>(null);
    }, ct);

    /// <summary>El importe vuelve a ser deuda del cliente.</summary>
    public Task<Resultado<ChequeDto>> RechazarAsync(Guid id, RechazarChequeDto datos, CancellationToken ct = default) => CambiarAsync(id, cheque =>
    {
        Resultado<ChequeDto>? error = null;
        var fecha = datos.Fecha ?? Hoy;
        if (cheque.Estado is EstadoCheque.Rechazado or EstadoCheque.Anulado)
        {
            error = Invalido("id", cheque.Estado == EstadoCheque.Rechazado ? "El cheque ya está rechazado." : "El cheque está anulado.");
        }
        else if (string.IsNullOrWhiteSpace(datos.Motivo))
        {
            error = Invalido("motivo", "Cargá el motivo del rechazo.");
        }
        else if (fecha > Hoy || fecha < cheque.FechaIngreso)
        {
            error = Invalido("fecha", "La fecha del rechazo tiene que estar entre el ingreso del cheque y hoy.");
        }
        else
        {
            cheque.Estado = EstadoCheque.Rechazado;
            cheque.FechaRechazo = fecha;
            cheque.MotivoRechazo = LectorPagos.Texto(datos.Motivo, 300);
            cheque.EntidadRechazo = LectorPagos.Texto(datos.Entidad, 200) ?? cheque.Destino ?? cheque.Banco;
            cheque.Observaciones = LectorPagos.Texto(datos.Observaciones, 1000) ?? cheque.Observaciones;
        }

        return Task.FromResult(error);
    }, ct);

    /// <summary>Por si se marcó por error: vuelve a donde estaba.</summary>
    public Task<Resultado<ChequeDto>> DeshacerRechazoAsync(Guid id, CancellationToken ct = default) => CambiarAsync(id, async cheque =>
    {
        if (cheque.Estado != EstadoCheque.Rechazado)
        {
            return Invalido("id", "El cheque no está rechazado.");
        }

        if (await contexto.AplicacionesRecibo.AnyAsync(a => a.ChequeId == id && !a.Recibo!.Anulado, ct))
        {
            return Invalido("id", "El cliente ya pagó este rechazo: anulá primero ese recibo.");
        }

        if (await contexto.AplicacionesPago.AnyAsync(a => a.ChequeId == id && !a.Pago!.Anulado, ct))
        {
            return Invalido("id", "El rechazo ya se le pagó al proveedor: anulá primero ese pago.");
        }

        cheque.Estado = cheque.CuentaBancariaId is not null ? EstadoCheque.Depositado : cheque.FechaEgreso is not null ? EstadoCheque.Entregado : EstadoCheque.EnCartera;
        cheque.FechaRechazo = null;
        cheque.MotivoRechazo = null;
        cheque.EntidadRechazo = null;
        return null;
    }, ct);

    private async Task<Resultado<ChequeDto>> CambiarAsync(Guid id, Func<Cheque, Task<Resultado<ChequeDto>?>> cambio, CancellationToken ct)
    {
        await using var transaccion = await contexto.Database.BeginTransactionAsync(ct);
        await BloquearAsync([id], ct);
        var cheque = await contexto.Cheques.Visibles(Modo).FirstOrDefaultAsync(c => c.Id == id, ct);
        if (cheque is null)
        {
            return Resultado<ChequeDto>.NoEncontrado();
        }

        if (Modo == ModoTrabajo.Gris)
        {
            return Invalido("modo", "En modo gris no se cambian los cheques: solo se consulta.");
        }

        if (await cambio(cheque) is { } error)
        {
            return error;
        }

        var resultado = await GuardarAsync(id, ct);
        await transaccion.CommitAsync(ct);
        return resultado;
    }

    /// <summary>Dos usuarios a la vez no usan el mismo cheque.</summary>
    private Task BloquearAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
        contexto.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM cheques WHERE id = ANY ({ids.ToArray()}) ORDER BY id FOR UPDATE", ct);

    private async Task<Resultado<ChequeDto>> GuardarAsync(Guid id, CancellationToken ct)
    {
        await contexto.SaveChangesAsync(ct);
        return Resultado<ChequeDto>.Ok((await ADtosAsync(contexto.Cheques.AsNoTracking().Where(c => c.Id == id), ct))[0]);
    }

    private static Resultado<ChequeDto>? Aplicar(Cheque cheque, GuardarChequeDto d)
    {
        if (LectorPagos.Texto(d.Banco, 100) is not { } banco || LectorPagos.Texto(d.Numero, 50) is not { } numero)
        {
            return Invalido("numero", "Cargá el banco y el número del cheque.");
        }

        if (d.Datos.FechaClearing < d.FechaCheque)
        {
            return Invalido("fechaClearing", "La fecha de clearing no puede ser anterior a la del cheque.");
        }

        cheque.Banco = banco;
        cheque.Numero = numero;
        cheque.FechaCheque = d.FechaCheque;
        cheque.Observaciones = LectorPagos.Texto(d.Observaciones, 1000);
        LectorPagos.Completar(cheque, d.Datos);
        return null;
    }

    private async Task<IReadOnlyList<ChequeDto>> ADtosAsync(IQueryable<Cheque> consulta, CancellationToken ct)
    {
        var filas = await consulta.Select(c => new
        {
            Cheque = c,
            Comprobante = contexto.Comprobantes.Where(x => x.Id == c.ComprobanteId).Select(x => new { x.Tipo, x.Letra, x.PuntoVenta, x.Numero }).FirstOrDefault(),
            Recibo = contexto.Recibos.Where(x => x.Id == c.ReciboId).Select(x => new { x.PuntoVenta, x.Numero }).FirstOrDefault(),
        }).ToListAsync(ct);
        return filas.Select(f =>
        {
            var c = f.Cheque;
            var origen = f.Comprobante is { } x ? Comprobante.FormatoNumero(x.Tipo, x.Letra, x.PuntoVenta, x.Numero)
                : f.Recibo is { } r ? Recibo.FormatoNumero(r.PuntoVenta, r.Numero) : null;
            return new ChequeDto(c.Id, c.Estado.ToString(), c.Banco, c.Numero, c.Importe, c.FechaIngreso, c.FechaCheque, c.Diferido, c.ClienteId, c.ClienteCodigo,
                c.RazonSocial, new DatosChequeDto(c.Sucursal, c.FechaClearing, c.DelCliente, c.Electronico, c.CodigoElectronico, c.NoALaOrden, c.Cruzado, c.Cuit,
                    c.NumeroCuenta, c.Titular), origen, c.FechaEgreso, c.Destino, c.FechaRechazo, c.MotivoRechazo, c.EntidadRechazo, c.Observaciones);
        }).ToList();
    }

    private static Resultado<ChequeDto> Invalido(string campo, string mensaje) => Resultado<ChequeDto>.Invalido(campo, mensaje);
}
