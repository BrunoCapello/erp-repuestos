using ErpRepuestos.Domain.Compras;
using ErpRepuestos.Domain.Tesoreria;
using ErpRepuestos.Domain.Ventas;
using ErpRepuestos.Infrastructure.Clientes;
using ErpRepuestos.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace ErpRepuestos.Infrastructure.Migracion;

/// <summary>Un comprobante con algo sin saldar.</summary>
/// <param name="Titular">El código visible del cliente o del proveedor.</param>
/// <param name="Numero">Punto de venta y número juntos: 500002445 es 0005-00002445.</param>
/// <param name="Pendiente">Negativo: a favor del titular.</param>
public sealed record PartidaOrigen(bool DeProveedor, string Titular, string Tipo, long Numero, DateOnly Fecha, DateOnly? Vencimiento, decimal Pendiente);

/// <param name="Codigo">El identificador interno.</param>
/// <param name="Numero">Banco, sucursal y número todo seguido, o solo el número.</param>
public sealed record ChequeOrigen(string Codigo, string Numero, decimal Importe, DateOnly Fecha, DateOnly? Clearing, string Cliente, bool DelCliente, string? Cuenta,
    string CodigoBanco, string? Banco, string CodigoSucursal, string? Sucursal, string? Cuit, bool NoALaOrden, bool Cruzado, string? Titular, bool Electronico,
    string? CodigoElectronico, DateOnly? Ingreso);

public sealed record SaldosOrigen(Circuito Circuito, IReadOnlyList<PartidaOrigen> Partidas, IReadOnlyList<ChequeOrigen> Cheques);

/// <summary>Los totales leídos, para compararlos con los del sistema anterior.</summary>
public sealed record TotalesSaldos(Circuito Circuito, int ComprobantesClientes, decimal DebenClientes, decimal AFavorClientes,
    int ComprobantesProveedores, decimal DebemosProveedores, decimal AFavorProveedores, int Cheques, decimal TotalCheques);

public sealed record InformeSaldos(IReadOnlyList<TotalesSaldos> Circuitos, int Nuevos, int Actualizados, int SinCambios, int Quitados,
    int ChequesNuevos, int ChequesYaCargados, int ChequesQuitados, IReadOnlyList<string> Avisos, bool Simulado);

/// <summary>
/// Trae lo que quedó sin saldar en las cuentas corrientes y los cheques en cartera del sistema anterior. Se puede repetir con una copia más
/// nueva: actualiza lo que cambió y quita lo que ya se saldó allá. Lo que ya se cobró, se pagó o se usó acá no se toca.
/// </summary>
public sealed class ServicioMigracionSaldos(ErpDbContext contexto)
{
    private const long PorPuntoVenta = 100_000_000;

    public async Task<InformeSaldos> ImportarAsync(IReadOnlyList<SaldosOrigen> origenes, bool simular, CancellationToken ct = default)
    {
        await using var transaccion = await contexto.Database.BeginTransactionAsync(ct);
        var avisos = new List<string>();
        var circuitos = origenes.Select(o => o.Circuito).ToList();
        var clientes = await contexto.Clientes.AsNoTracking().Select(c => new Titular(c.Id, c.Codigo, c.RazonSocial)).ToDictionaryAsync(c => c.Codigo, ct);
        var proveedores = await contexto.Proveedores.AsNoTracking().Select(p => new Titular(p.Id, p.Codigo, p.RazonSocial)).ToDictionaryAsync(p => p.Codigo, ct);

        var cargados = await contexto.SaldosIniciales.Where(s => circuitos.Contains(s.Circuito)).ToDictionaryAsync(s => s.ClaveOrigen, ct);
        var usados = (await contexto.AplicacionesRecibo.Where(a => a.SaldoInicialId != null).Select(a => a.SaldoInicialId!.Value).ToListAsync(ct))
            .Concat(await contexto.AplicacionesPago.Where(a => a.SaldoInicialId != null).Select(a => a.SaldoInicialId!.Value).ToListAsync(ct)).ToHashSet();
        int nuevos = 0, actualizados = 0, iguales = 0, quitados = 0;
        foreach (var o in origenes)
        {
            foreach (var p in o.Partidas)
            {
                var importe = Math.Round(p.Pendiente, 2, MidpointRounding.AwayFromZero);
                if (importe == 0)
                {
                    continue;
                }

                var numero = $"{p.Numero / PorPuntoVenta:0000}-{p.Numero % PorPuntoVenta:00000000}";
                if (!(p.DeProveedor ? proveedores : clientes).TryGetValue(p.Titular, out var titular))
                {
                    avisos.Add($"Se salteó {p.Tipo} {numero} por {importe:N2}: el {(p.DeProveedor ? "proveedor" : "cliente")} {p.Titular} no está cargado. Importá primero los maestros.");
                    continue;
                }

                var clave = $"{o.Circuito}|{(p.DeProveedor ? "P" : "C")}|{p.Titular}|{p.Tipo}|{p.Numero}";
                var vencimiento = p.Vencimiento < p.Fecha ? p.Fecha : p.Vencimiento;
                if (!cargados.Remove(clave, out var saldo))
                {
                    contexto.SaldosIniciales.Add(new SaldoInicial
                    {
                        Circuito = o.Circuito, ClienteId = p.DeProveedor ? null : titular.Id, ProveedorId = p.DeProveedor ? titular.Id : null,
                        Tipo = p.Tipo, Nombre = Nombre(p.Tipo, p.DeProveedor ? Circuito.Blanco : o.Circuito), Numero = numero,
                        Fecha = p.Fecha, FechaVencimiento = vencimiento, Importe = importe, ClaveOrigen = clave,
                    });
                    nuevos++;
                }
                else if (saldo.Importe == importe && saldo.Fecha == p.Fecha && saldo.FechaVencimiento == vencimiento)
                {
                    iguales++;
                }
                else if (usados.Contains(saldo.Id))
                {
                    iguales++;
                    avisos.Add($"{p.Tipo} {numero} de {titular.Codigo} cambió en el sistema anterior ({importe:N2}, acá {saldo.Importe:N2}), pero ya tiene un pago acá: no se tocó.");
                }
                else
                {
                    (saldo.Importe, saldo.Fecha, saldo.FechaVencimiento) = (importe, p.Fecha, vencimiento);
                    actualizados++;
                }
            }
        }

        // Lo que quedó sin aparecer ya se saldó en el sistema anterior.
        foreach (var saldo in cargados.Values)
        {
            if (usados.Contains(saldo.Id))
            {
                iguales++;
                avisos.Add($"{saldo.Tipo} {saldo.Numero} ya figura saldado en el sistema anterior, pero también tiene un pago acá: revisalo.");
                continue;
            }

            contexto.SaldosIniciales.Remove(saldo);
            quitados++;
        }

        var (chequesNuevos, chequesIguales, chequesQuitados) = await ChequesAsync(origenes, circuitos, clientes, avisos, ct);
        await contexto.SaveChangesAsync(ct);
        if (!simular)
        {
            await transaccion.CommitAsync(ct);
        }

        contexto.ChangeTracker.Clear();
        return new InformeSaldos(origenes.Select(Totales).ToList(), nuevos, actualizados, iguales, quitados, chequesNuevos, chequesIguales, chequesQuitados, avisos, simular);
    }

    private async Task<(int Nuevos, int Iguales, int Quitados)> ChequesAsync(IReadOnlyList<SaldosOrigen> origenes, List<Circuito> circuitos,
        Dictionary<string, Titular> clientes, List<string> avisos, CancellationToken ct)
    {
        var cargados = await contexto.Cheques.Where(c => circuitos.Contains(c.Circuito)).ToListAsync(ct);
        var importados = cargados.Where(c => c.ClaveOrigen is not null).ToDictionary(c => c.ClaveOrigen!);
        var aMano = cargados.Where(c => c.ClaveOrigen is null && c.Estado != EstadoCheque.Anulado)
            .Select(c => (c.Circuito, c.CodigoBanco, Numero: c.Numero.TrimStart('0'), c.Importe)).ToHashSet();
        int nuevos = 0, iguales = 0, quitados = 0;
        foreach (var o in origenes)
        {
            foreach (var c in o.Cheques)
            {
                var clave = $"{o.Circuito}|{c.Codigo}";
                var numero = NumeroCheque.Leer(c.Numero);
                var banco = NumeroCheque.Codigo(c.CodigoBanco) ?? numero.Banco;
                var importe = Math.Round(c.Importe, 2, MidpointRounding.AwayFromZero);
                if (importados.Remove(clave) || aMano.Contains((o.Circuito, banco, numero.Numero.TrimStart('0'), importe)))
                {
                    iguales++;
                    continue;
                }

                if (!clientes.TryGetValue(c.Cliente, out var cliente))
                {
                    avisos.Add($"Se salteó el cheque {numero.Numero} por {importe:N2}: el cliente {c.Cliente} no está cargado. Importá primero los maestros.");
                    continue;
                }

                contexto.Cheques.Add(new Cheque
                {
                    Circuito = o.Circuito, Banco = Recortar(c.Banco, 100) ?? "Sin banco", CodigoBanco = banco, Sucursal = Recortar(c.Sucursal, 100),
                    CodigoSucursal = NumeroCheque.Codigo(c.CodigoSucursal) ?? numero.Sucursal, Numero = numero.Numero, Importe = importe,
                    FechaIngreso = c.Ingreso ?? c.Fecha, FechaCheque = c.Fecha, FechaClearing = c.Clearing < c.Fecha ? c.Fecha : c.Clearing, DelCliente = c.DelCliente,
                    Electronico = c.Electronico, CodigoElectronico = Recortar(c.CodigoElectronico, 50), NoALaOrden = c.NoALaOrden, Cruzado = c.Cruzado,
                    Cuit = ServicioClientes.NormalizarCuit(c.Cuit) is { } cuit && ServicioClientes.CuitValido(cuit) ? cuit : null,
                    NumeroCuenta = Recortar(c.Cuenta, 50), Titular = Recortar(c.Titular, 200), ClienteId = cliente.Id, ClienteCodigo = cliente.Codigo,
                    RazonSocial = cliente.RazonSocial, Observaciones = "Venía en cartera del sistema anterior.", ClaveOrigen = clave,
                });
                nuevos++;
            }
        }

        var enPagos = (await contexto.Set<MedioPagoProveedor>().Where(m => m.ChequeId != null).Select(m => m.ChequeId!.Value).ToListAsync(ct)).ToHashSet();
        foreach (var cheque in importados.Values.Where(c => c.Estado == EstadoCheque.EnCartera))
        {
            // Si acá ya se depositó o se entregó es lo esperable; si sigue en cartera, salió allá después de la primera importación.
            if (enPagos.Contains(cheque.Id))
            {
                avisos.Add($"El cheque {cheque.Numero} ya no está en la cartera del sistema anterior, pero figura en un pago anulado de acá: anulalo a mano si corresponde.");
            }
            else
            {
                contexto.Cheques.Remove(cheque);
                quitados++;
            }
        }

        return (nuevos, iguales, quitados);
    }

    private static TotalesSaldos Totales(SaldosOrigen o)
    {
        decimal Suma(bool deProveedor, int signo) => o.Partidas.Where(p => p.DeProveedor == deProveedor && Math.Sign(p.Pendiente) == signo).Sum(p => Math.Round(p.Pendiente, 2, MidpointRounding.AwayFromZero));
        return new TotalesSaldos(o.Circuito, o.Partidas.Count(p => !p.DeProveedor), Suma(false, 1), Suma(false, -1),
            o.Partidas.Count(p => p.DeProveedor), Suma(true, 1), Suma(true, -1), o.Cheques.Count, o.Cheques.Sum(c => c.Importe));
    }

    private static string Nombre(string tipo, Circuito circuito) => tipo switch
    {
        "CI" => "Crédito interno",
        "DI" => "Débito interno",
        "SIV" or "SIC" => "Saldo al inicio",
        _ when tipo.StartsWith("NC", StringComparison.Ordinal) => TipoComprobante.NotaCredito.Nombre(circuito),
        _ when tipo.StartsWith("ND", StringComparison.Ordinal) => TipoComprobante.NotaDebito.Nombre(circuito),
        _ when tipo.StartsWith('F') => TipoComprobante.Factura.Nombre(circuito),
        _ => "Comprobante",
    };

    private static string? Recortar(string? texto, int largo) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim() is var t && t.Length > largo ? t[..largo] : t;

    private sealed record Titular(Guid Id, string Codigo, string RazonSocial);
}
