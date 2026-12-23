using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Clientes;
using ErpRepuestos.Domain.Configuracion;
using ErpRepuestos.Domain.Tesoreria;
using ErpRepuestos.Domain.Ventas;

namespace ErpRepuestos.Infrastructure.Tesoreria;

/// <summary>Controla los medios de pago que llegan de las pantallas y arma los cheques recibidos.</summary>
internal static class LectorPagos
{
    /// <param name="signo">+1 si entra o sale plata; -1 en una devolución.</param>
    /// <param name="retenciones">En una devolución no se admiten.</param>
    /// <param name="saldoAFavor">Solo la factura: en una cobranza el crédito se marca en la cuenta.</param>
    public static (T? Pago, string? Error) Leer<T>(NuevoPagoDto p, int signo, bool retenciones = false, bool saldoAFavor = false)
        where T : LineaPago, new()
    {
        if (!Enum.TryParse<MedioPago>(p.Medio, ignoreCase: false, out var medio) || !Enum.IsDefined(medio))
        {
            return (null, "El medio tiene que ser Efectivo, Dolares, Tarjeta, Transferencia, Cheque, Retencion, SaldoAFavor o CuentaCorriente.");
        }

        if (medio == MedioPago.Retencion && !retenciones)
        {
            return (null, "En una devolución no se cargan retenciones.");
        }

        if (medio == MedioPago.SaldoAFavor && !saldoAFavor)
        {
            return (null, "El saldo a favor se usa al cobrar una factura. En la cobranza, marcá el crédito en la cuenta.");
        }

        if (medio == MedioPago.ChequePropio)
        {
            return (null, "Los cheques propios se cargan en el pago a un proveedor.");
        }

        var importe = p.Importe;
        if (medio == MedioPago.Dolares)
        {
            if (p.MontoDolares is not { } usd || usd == 0 || p.Cotizacion is not > 0)
            {
                return (null, "Para usar dólares cargá el monto en dólares y la cotización.");
            }

            importe = CalculadoraComprobante.Redondear(usd * p.Cotizacion.Value);
        }

        if (importe == 0 || Math.Sign(importe) != signo)
        {
            return (null, signo < 0 ? "En una devolución los importes van en negativo." : "El importe tiene que ser mayor a cero.");
        }

        if (decimal.Round(importe, 2) != importe)
        {
            return (null, "El importe admite hasta 2 decimales.");
        }

        var detalle = Texto(p.Detalle, 100);
        var numero = Texto(p.Numero, 50);
        switch (medio)
        {
            case MedioPago.Tarjeta when detalle is null:
                return (null, "Elegí la tarjeta y el plan.");
            case MedioPago.Tarjeta when numero is null:
                return (null, signo < 0 ? "Cargá el número de cupón de la venta original." : "Cargá el número de cupón del posnet.");
            case MedioPago.Tarjeta when p.Cuotas is < 1 or > 99:
                return (null, "Las cuotas tienen que estar entre 1 y 99.");
            case MedioPago.Transferencia when detalle is null:
                return (null, "Elegí la cuenta de la transferencia.");
            case MedioPago.Cheque when detalle is null || numero is null || p.Fecha is null:
                return (null, "Del cheque cargá el banco, el número y la fecha de cobro.");
            case MedioPago.Retencion when detalle is null || numero is null:
                return (null, "De la retención cargá el impuesto y el número de certificado.");
        }

        return (new T
        {
            Medio = medio,
            Importe = importe,
            Detalle = detalle,
            Numero = numero,
            Cuotas = medio == MedioPago.Tarjeta ? p.Cuotas ?? 1 : null,
            MontoDolares = medio == MedioPago.Dolares ? p.MontoDolares : null,
            Cotizacion = medio == MedioPago.Dolares ? p.Cotizacion : null,
            Fecha = medio is MedioPago.Cheque or MedioPago.Retencion ? p.Fecha : null,
        }, null);
    }

    public static Cheque Cheque(LineaPago pago, DatosChequeDto? datos, Cliente cliente, Circuito circuito, DateOnly ingreso)
    {
        var cheque = new Cheque
        {
            Circuito = circuito,
            Banco = pago.Detalle!,
            Numero = pago.Numero!,
            Importe = pago.Importe,
            FechaIngreso = ingreso,
            FechaCheque = pago.Fecha!.Value,
            ClienteId = cliente.Id,
            ClienteCodigo = cliente.Codigo,
            RazonSocial = cliente.RazonSocial,
        };
        Completar(cheque, datos ?? new DatosChequeDto());
        return cheque;
    }

    /// <summary>Lo que no es imprescindible para recibirlo. Sin fecha de clearing, se toma la del cheque.</summary>
    public static void Completar(Cheque cheque, DatosChequeDto datos)
    {
        cheque.FechaClearing = datos.FechaClearing ?? cheque.FechaCheque;
        cheque.Sucursal = Texto(datos.Sucursal, 100);
        cheque.CodigoBanco = NumeroCheque.Codigo(datos.CodigoBanco);
        cheque.CodigoSucursal = NumeroCheque.Codigo(datos.CodigoSucursal);
        cheque.DelCliente = datos.DelCliente;
        cheque.Electronico = datos.Electronico;
        cheque.CodigoElectronico = datos.Electronico ? Texto(datos.CodigoElectronico, 50) : null;
        cheque.NoALaOrden = datos.NoALaOrden;
        cheque.Cruzado = datos.Cruzado;
        cheque.Cuit = Texto(datos.Cuit, 13)?.Replace("-", "");
        cheque.NumeroCuenta = Texto(datos.NumeroCuenta, 50);
        cheque.Titular = Texto(datos.Titular, 200);
    }

    /// <summary>
    /// Completa los números de banco y sucursal que no vinieron, buscando por el nombre, y separa el número si se escribió
    /// completo (banco, sucursal y cheque seguidos).
    /// </summary>
    public static async Task NumerarAsync(this ErpDbContext contexto, Cheque cheque, CancellationToken ct)
    {
        if (NumeroCheque.Leer(cheque.Numero) is { Banco: not null } n)
        {
            (cheque.CodigoBanco, cheque.CodigoSucursal, cheque.Numero) = (n.Banco, n.Sucursal, n.Numero);
        }

        var nombre = cheque.Banco.ToLower();
        var bancos = contexto.TablasAuxiliares.AsNoTracking().Where(b => b.Tipo == TipoTabla.Banco);
        var banco = cheque.CodigoBanco is { } codigo
            ? await bancos.FirstOrDefaultAsync(b => b.Codigo == codigo, ct)
            : await bancos.FirstOrDefaultAsync(b => b.Nombre.ToLower() == nombre, ct);
        if (banco is null)
        {
            return;
        }

        cheque.CodigoBanco = NumeroCheque.Codigo(banco.Codigo);
        var sucursales = contexto.SucursalesBancos.AsNoTracking().Where(s => s.BancoId == banco.Id);
        if (cheque.CodigoSucursal is { } sucursal)
        {
            cheque.Sucursal ??= (await sucursales.FirstOrDefaultAsync(s => s.Codigo == sucursal, ct))?.Nombre;
        }
        else if (cheque.Sucursal?.ToLower() is { } texto && await sucursales.Where(s => s.Nombre.ToLower() == texto).Take(2).ToListAsync(ct) is [var unica])
        {
            cheque.CodigoSucursal = unica.Codigo;
        }
    }

    /// <summary>Anota a qué cuenta propia (en pesos) fue cada transferencia: así aparece en sus movimientos.</summary>
    public static async Task AsignarCuentasAsync(this ErpDbContext contexto, IEnumerable<LineaPago> pagos, CancellationToken ct)
    {
        var transferencias = pagos.Where(p => p.Medio == MedioPago.Transferencia).ToList();
        if (transferencias.Count == 0)
        {
            return;
        }

        var cuentas = await contexto.CuentasBancarias.AsNoTracking().Where(c => c.Activo && c.Moneda == Moneda.Pesos).ToListAsync(ct);
        foreach (var pago in transferencias)
        {
            pago.CuentaBancariaId = cuentas.FirstOrDefault(c => string.Equals(c.Nombre, pago.Detalle, StringComparison.OrdinalIgnoreCase))?.Id;
        }
    }

    /// <summary>Sin espacios de más y cortado al largo; null si está vacío.</summary>
    public static string? Texto(string? t, int largo) =>
        string.IsNullOrWhiteSpace(t) ? null : t.Trim().Length > largo ? t.Trim()[..largo] : t.Trim();
}
