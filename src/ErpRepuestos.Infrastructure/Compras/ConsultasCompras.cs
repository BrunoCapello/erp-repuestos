using ErpRepuestos.Contratos.Compras;
using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Domain.Compras;
using ErpRepuestos.Domain.Tesoreria;
using ErpRepuestos.Domain.Ventas;
using ErpRepuestos.Infrastructure.Inventario;
using ErpRepuestos.Infrastructure.Persistencia;
using ErpRepuestos.Infrastructure.Tesoreria;
using ErpRepuestos.Infrastructure.Ventas;
using Microsoft.EntityFrameworkCore;

namespace ErpRepuestos.Infrastructure.Compras;

/// <summary>Artículos para comprar y listados de comprobantes de compra.</summary>
public sealed class ConsultasCompras(ErpDbContext contexto, IModoActual modoActual)
{
    private const int MaximoResultados = 100;

    /// <summary>Por palabras sueltas en cualquier orden, igual que en la venta.</summary>
    public async Task<IReadOnlyList<ArticuloCompraDto>> ArticulosAsync(string? texto, Guid? proveedorId, CancellationToken ct = default)
    {
        var limpio = texto?.Trim() ?? "";
        if (limpio.Length == 0)
        {
            return [];
        }

        var consulta = contexto.Articulos.AsNoTracking().Where(a => a.Activo);
        foreach (var palabra in limpio.Split(' ', StringSplitOptions.RemoveEmptyEntries).Distinct().Take(8))
        {
            var patron = Busqueda.Contiene(palabra);
            consulta = consulta.Where(a => EF.Functions.ILike(a.Descripcion, patron, "\\") || a.Codigo == palabra || a.CodigosAlternativos.Contains(palabra));
        }

        return await ADtoAsync(await consulta.Include(a => a.Marca).OrderBy(a => a.Descripcion).Take(MaximoResultados).ToListAsync(ct), proveedorId, ct);
    }

    public async Task<ArticuloCompraDto?> ArticuloPorCodigoAsync(string codigo, Guid? proveedorId, CancellationToken ct = default)
    {
        var limpio = codigo.Trim();
        var activos = contexto.Articulos.AsNoTracking().Include(a => a.Marca).Where(a => a.Activo);
        var articulo = await activos.FirstOrDefaultAsync(a => a.Codigo == limpio, ct);
        if (articulo is null && Articulo.CodigoValido(limpio))
        {
            var numero = Domain.Comun.CodigoVisible.Numero(limpio);
            var mismos = await activos.Where(a => a.CodigoNumero == numero).Take(2).ToListAsync(ct);
            articulo = mismos.Count == 1 ? mismos[0] : null;
        }

        articulo ??= await activos.OrderBy(a => a.Codigo).FirstOrDefaultAsync(a => a.CodigoBarras == limpio, ct);
        return articulo is null ? null : (await ADtoAsync([articulo], proveedorId, ct))[0];
    }

    /// <summary>
    /// Lo que conviene pedir: artículos donde el stock, menos lo que pidieron los clientes, más lo que ya se encargó, queda por
    /// debajo del mínimo (o de cero).
    /// </summary>
    /// <param name="soloDelProveedor">Solo lo que ya se le compró alguna vez a ese proveedor.</param>
    public async Task<IReadOnlyList<ArticuloCompraDto>> FaltantesAsync(Guid? proveedorId, bool soloDelProveedor, CancellationToken ct = default)
    {
        var comprometido = await contexto.ComprometidoAsync(null, ct);
        var pedidos = comprometido.Keys.ToList();
        var consulta = contexto.Articulos.AsNoTracking().Include(a => a.Marca).Where(a => a.Activo && (a.StockMinimo > 0 || pedidos.Contains(a.Id)));
        if (soloDelProveedor)
        {
            consulta = consulta.Where(a => contexto.ItemsCompra.Any(i => i.ArticuloId == a.Id && i.Comprobante!.ProveedorId == proveedorId && !i.Comprobante.Anulado));
        }

        return (await ADtoAsync(await consulta.ToListAsync(ct), proveedorId, ct)).Where(a => a.Sugerido > 0).OrderBy(a => a.Descripcion).ToList();
    }

    public async Task<IReadOnlyList<CompraResumenDto>> BuscarAsync(FiltroComprasDto f, CancellationToken ct = default)
    {
        var consulta = contexto.Compras.AsNoTracking().Visibles(modoActual.Modo);
        consulta = Enum.TryParse<TipoCompra>(f.Tipo, out var tipo) ? consulta.Where(c => c.Tipo == tipo) : consulta.Where(c => c.Tipo != TipoCompra.OrdenCompra);
        if (f.Desde is { } desde)
        {
            consulta = consulta.Where(c => c.Fecha >= desde);
        }

        if (f.Hasta is { } hasta)
        {
            consulta = consulta.Where(c => c.Fecha <= hasta);
        }

        if (f.ProveedorId is { } proveedor)
        {
            consulta = consulta.Where(c => c.ProveedorId == proveedor);
        }

        if (!f.Anulados)
        {
            consulta = consulta.Where(c => !c.Anulado);
        }

        if (f.Pendientes)
        {
            consulta = consulta.Where(c => !c.Anulado && c.Items.Any(i => i.CantidadRecibida < i.Cantidad));
        }

        if (!string.IsNullOrWhiteSpace(f.Texto))
        {
            var texto = f.Texto.Trim();
            var patron = Busqueda.Contiene(texto);
            var numero = long.TryParse(texto, out var n) ? n : -1;
            consulta = consulta.Where(c => EF.Functions.ILike(c.RazonSocial, patron, "\\") || c.ProveedorCodigo == texto || c.Numero == numero);
        }

        var filas = await consulta.OrderByDescending(c => c.Fecha).ThenByDescending(c => c.RegistradoEn).Take(1000).Include(c => c.Items).ToListAsync(ct);
        return filas.Select(c => new CompraResumenDto(c.Id, c.Tipo.ToString(), c.Tipo.Nombre(), c.NumeroCompleto, c.Fecha, c.Tipo == TipoCompra.OrdenCompra ? c.FechaEntrega : c.FechaVencimiento,
            c.ProveedorCodigo, c.RazonSocial, c.ClaseComprobante, c.Moneda.ToString(), c.Neto + c.Exento, c.Iva, c.Total, CalculadoraComprobante.Redondear(c.Total * c.Cambio), Estado(c), c.Usuario)).ToList();
    }

    public async Task<CompraDto?> ObtenerAsync(Guid id, CancellationToken ct = default) =>
        await contexto.Compras.AsNoTracking().Visibles(modoActual.Modo).Include(c => c.Items).FirstOrDefaultAsync(c => c.Id == id, ct) is { } c ? ADto(c) : null;

    /// <summary>El número que va a llevar la próxima orden de compra (se confirma al grabar).</summary>
    public async Task<string> ProximaOrdenAsync(CancellationToken ct = default)
    {
        var circuito = modoActual.Modo == ModoTrabajo.Negro ? Circuito.Negro : Circuito.Blanco;
        var ultimo = await contexto.Compras.Where(c => c.Tipo == TipoCompra.OrdenCompra && c.Circuito == circuito).MaxAsync(c => (long?)c.Numero, ct) ?? 0;
        return ComprobanteCompra.FormatoNumero(TipoCompra.OrdenCompra, "X", 0, ultimo + 1);
    }

    public async Task<SaldoProveedorDto?> SaldoAsync(Guid proveedorId, CancellationToken ct = default)
    {
        var limite = await contexto.Proveedores.Where(p => p.Id == proveedorId).Select(p => new { p.LimiteCredito }).FirstOrDefaultAsync(ct);
        return limite is null ? null : new SaldoProveedorDto(await contexto.SaldoProveedorAsync(proveedorId, modoActual.Modo, ct), limite.LimiteCredito);
    }

    internal static CompraDto ADto(ComprobanteCompra c) => new(c.Id, c.Tipo.ToString(), c.Tipo.Nombre(), c.Letra, c.NumeroCompleto, Estado(c), c.Fecha, c.FechaRecepcion, c.FechaVencimiento,
        c.FechaEntrega, c.FechaImputable, c.RegistradoEn, c.Usuario, c.ProveedorId, c.ProveedorCodigo, c.RazonSocial, c.Cuit, c.DepositoId, c.Atencion, c.CuentaCorriente,
        c.ClaseComprobante, c.CuentaContable, c.Transporte, c.Moneda.ToString(), c.Cotizacion, c.MueveStock, CalculadoraCompra.DiscriminaIva(c.Circuito, c.Letra),
        c.DescuentoPorcentaje, c.Neto, c.Exento, c.Iva, c.ImpuestosInternos, c.PercepcionIva, c.PercepcionIibb, c.Otros, c.Total,
        CalculadoraComprobante.Redondear(c.Total * c.Cambio), c.ComprobanteAsociadoId, c.Observaciones, c.Anulado, c.MotivoAnulacion, c.AnuladoPor, c.AnuladoEn,
        c.Items.OrderBy(i => i.Linea).Select(i => new ItemCompraDto(i.Id, i.ArticuloId, i.Codigo, i.Descripcion, i.Cantidad, i.PrecioUnitario, i.PrecioAnterior, i.Bonificacion,
            i.PorcentajeIva, i.Total, i.ActualizaCosto, i.CantidadRecibida, c.Tipo == TipoCompra.OrdenCompra && !c.Anulado ? i.Pendiente : 0)).ToList());

    private static string Estado(ComprobanteCompra c) => c.Tipo != TipoCompra.OrdenCompra ? c.Anulado ? "Anulado" : "Vigente"
        : c.Anulado ? "Anulada"
        : c.Items.All(i => i.Pendiente == 0) ? "Recibida"
        : c.Items.Any(i => i.CantidadRecibida > 0) ? "Parcial" : "Pendiente";

    private async Task<IReadOnlyList<ArticuloCompraDto>> ADtoAsync(List<Articulo> articulos, Guid? proveedorId, CancellationToken ct)
    {
        var ids = articulos.Select(a => a.Id).ToList();
        var stock = await contexto.StockTotalAsync(ids, ct);
        var comprometido = await contexto.ComprometidoAsync(ids, ct);
        var porRecibir = await contexto.PorRecibirAsync(ids, ct);
        var ultimas = proveedorId is null ? [] : (await contexto.ItemsCompra.AsNoTracking()
                .Where(i => i.ArticuloId != null && ids.Contains(i.ArticuloId.Value) && i.Comprobante!.ProveedorId == proveedorId && i.Comprobante.Tipo == TipoCompra.Factura && !i.Comprobante.Anulado)
                .Select(i => new { Id = i.ArticuloId!.Value, i.PrecioUnitario, i.Comprobante!.Moneda, i.Comprobante.Fecha, i.Comprobante.RegistradoEn })
                .ToListAsync(ct))
            .GroupBy(x => x.Id).ToDictionary(g => g.Key, g => g.OrderBy(x => x.Fecha).ThenBy(x => x.RegistradoEn).Last());
        return articulos.Select(a =>
        {
            var hay = stock.GetValueOrDefault(a.Id);
            var pedido = comprometido.GetValueOrDefault(a.Id);
            var llega = porRecibir.GetValueOrDefault(a.Id);
            var ultima = ultimas.GetValueOrDefault(a.Id);
            return new ArticuloCompraDto(a.Id, a.Codigo, a.Descripcion, a.Marca?.Nombre, a.Costo, a.MonedaCosto.ToString(), a.AlicuotaIva.Porcentaje(), hay, a.StockMinimo, pedido, llega,
                ultima?.PrecioUnitario, ultima?.Moneda.ToString(), ultima?.Fecha, Math.Max(0, a.StockMinimo - (hay - pedido + llega)));
        }).ToList();
    }
}

internal static class ExtensionesCompras
{
    public static IQueryable<ComprobanteCompra> Visibles(this IQueryable<ComprobanteCompra> compras, ModoTrabajo modo) => modo switch
    {
        ModoTrabajo.Blanco => compras.Where(c => c.Circuito == Circuito.Blanco),
        ModoTrabajo.Negro => compras.Where(c => c.Circuito == Circuito.Negro),
        _ => compras,
    };

    public static IQueryable<PagoProveedor> Visibles(this IQueryable<PagoProveedor> pagos, ModoTrabajo modo) => modo switch
    {
        ModoTrabajo.Blanco => pagos.Where(p => p.Circuito == Circuito.Blanco),
        ModoTrabajo.Negro => pagos.Where(p => p.Circuito == Circuito.Negro),
        _ => pagos,
    };

    /// <summary>Lo que se le debe, en pesos: comprobantes y cheques que volvieron rechazados, menos pagos.</summary>
    public static async Task<decimal> SaldoProveedorAsync(this ErpDbContext contexto, Guid proveedorId, ModoTrabajo modo, CancellationToken ct)
    {
        var comprobantes = await contexto.Compras.Visibles(modo).Where(c => c.ProveedorId == proveedorId && !c.Anulado).SumAsync(c => (decimal?)c.ImporteCuentaCorriente, ct) ?? 0;
        var pagado = await contexto.PagosProveedor.Visibles(modo).Where(p => p.ProveedorId == proveedorId && !p.Anulado).SumAsync(p => (decimal?)(p.Total + p.Descuento), ct) ?? 0;
        var terceros = await contexto.Cheques.Visibles(modo).Where(c => c.ProveedorId == proveedorId && c.Estado == EstadoCheque.Rechazado).SumAsync(c => (decimal?)c.Importe, ct) ?? 0;
        var propios = await contexto.ChequesPropios.Visibles(modo).Where(c => c.ProveedorId == proveedorId && c.Estado == EstadoChequePropio.Rechazado).SumAsync(c => (decimal?)c.Importe, ct) ?? 0;
        return comprobantes - pagado + terceros + propios;
    }
}
