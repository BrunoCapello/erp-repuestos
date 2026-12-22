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
public sealed class ConsultasCompras(ErpDbContext contexto, IModoActual modoActual, TimeProvider reloj)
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

    /// <summary>Por el código que le da el proveedor. Puede haber más de uno: a veces usa el mismo para dos artículos nuestros.</summary>
    public async Task<IReadOnlyList<ArticuloCompraDto>> PorCodigoOrigenAsync(string? codigo, Guid proveedorId, CancellationToken ct = default)
    {
        var limpio = codigo?.Trim().ToLowerInvariant() ?? "";
        return limpio.Length == 0 ? [] : await ADtoAsync(await contexto.Articulos.AsNoTracking().Include(a => a.Marca)
            .Where(a => a.Activo && a.Proveedores.Any(p => p.ProveedorId == proveedorId && p.CodigoArticulo != null && p.CodigoArticulo.Trim().ToLower() == limpio))
            .OrderBy(a => a.Descripcion).Take(MaximoResultados).ToListAsync(ct), proveedorId, ct);
    }

    /// <summary>Todo lo que trae un proveedor, según la solapa Proveedores de cada artículo.</summary>
    public async Task<IReadOnlyList<ArticuloCompraDto>> DelProveedorAsync(FiltroArticulosProveedorDto f, CancellationToken ct = default)
    {
        var consulta = contexto.Articulos.AsNoTracking().Include(a => a.Marca).Include(a => a.Rubro)
            .Where(a => a.Activo && a.Proveedores.Any(p => p.ProveedorId == f.ProveedorId)
                && (f.CodigoDesde == null || a.CodigoNumero >= f.CodigoDesde) && (f.CodigoHasta == null || a.CodigoNumero <= f.CodigoHasta)
                && (f.Marca == null || a.MarcaId == f.Marca) && (f.Rubro == null || a.RubroId == f.Rubro));
        foreach (var palabra in Palabras(f.Descripcion))
        {
            var patron = Busqueda.Contiene(palabra);
            consulta = consulta.Where(a => EF.Functions.ILike(a.Descripcion, patron, "\\"));
        }

        var filas = await ADtoAsync(await consulta.OrderBy(a => a.Descripcion).ToListAsync(ct), f.ProveedorId, ct);
        return f.Stock switch
        {
            "BajoMinimo" => filas.Where(a => a.Sugerido > 0).ToList(),
            "SinStock" => filas.Where(a => a.Stock <= 0).ToList(),
            _ => filas,
        };
    }

    /// <summary>
    /// Lo que cobra cada proveedor, el costo de hoy y lo vendido en los últimos meses completos. Lo vendido es de todos los modos:
    /// la mercadería que hay que reponer es la misma.
    /// </summary>
    public async Task<PreciosArticuloDto?> PreciosAsync(Guid articuloId, int meses, CancellationToken ct = default)
    {
        var articulo = await contexto.Articulos.AsNoTracking().FirstOrDefaultAsync(a => a.Id == articuloId, ct);
        if (articulo is null)
        {
            return null;
        }

        var vinculos = await contexto.ArticulosProveedor.AsNoTracking().Include(v => v.Proveedor).Where(v => v.ArticuloId == articuloId && v.Proveedor!.Activo).ToListAsync(ct);
        var ultimas = await UltimasComprasAsync([articuloId], null, ct);
        var precios = vinculos
            .Select(v => (Vinculo: v, Precio: PrecioDe(v, ultimas.GetValueOrDefault((articuloId, v.ProveedorId)))))
            .Where(x => x.Precio is not null)
            .Select(x => new PrecioCompraDto(x.Vinculo.ProveedorId, x.Vinculo.Proveedor!.RazonSocial, x.Vinculo.CodigoArticulo, x.Precio!.Valor, x.Precio.Moneda.ToString(),
                x.Vinculo.Proveedor.Bonificacion, x.Precio.Vigencia))
            .OrderByDescending(p => p.Vigencia).ThenBy(p => p.Proveedor)
            .Append(new PrecioCompraDto(null, "Costo de reposición", null, articulo.Costo, articulo.MonedaCosto.ToString(), 0,
                articulo.CostoModificadoEn is { } cambio ? DateOnly.FromDateTime(cambio.LocalDateTime) : null))
            .ToList();

        var hoy = DateOnly.FromDateTime(reloj.GetLocalNow().DateTime);
        var hasta = new DateOnly(hoy.Year, hoy.Month, 1);
        var desde = hasta.AddMonths(-Math.Clamp(meses, 1, 24));
        var ventas = await contexto.Comprobantes.AsNoTracking()
            .Where(c => !c.Anulado && (c.Tipo == TipoComprobante.Factura || c.Tipo == TipoComprobante.NotaCredito) && c.Fecha >= desde && c.Fecha < hasta)
            .SelectMany(c => c.Items.Where(i => i.ArticuloId == articuloId), (c, i) => new { c.Id, c.Tipo, c.Fecha, i.Cantidad })
            .ToListAsync(ct);
        var demanda = Enumerable.Range(0, Math.Clamp(meses, 1, 24)).Select(n => desde.AddMonths(n))
            .Select(m => (Mes: m, Ventas: ventas.Where(v => v.Fecha.Year == m.Year && v.Fecha.Month == m.Month).ToList()))
            .Select(x => new DemandaMesDto(x.Mes.Year, x.Mes.Month, x.Ventas.Sum(v => v.Cantidad),
                x.Ventas.Where(v => v.Tipo == TipoComprobante.Factura).Select(v => v.Id).Distinct().Count()))
            .ToList();
        return new PreciosArticuloDto(precios, demanda);
    }

    private static IEnumerable<string> Palabras(string? texto) =>
        (texto ?? "").Split([' ', '%'], StringSplitOptions.RemoveEmptyEntries).Distinct().Take(8);

    private sealed record Precio(decimal Valor, Moneda Moneda, DateOnly? Vigencia);

    private sealed record UltimaCompra(decimal Precio, Moneda Moneda, DateOnly Fecha);

    /// <summary>El de su lista o el de la última compra: manda el más nuevo.</summary>
    private static Precio? PrecioDe(ArticuloProveedor? vinculo, UltimaCompra? ultima) =>
        ultima is not null && (vinculo?.Precio is null || !(vinculo.VigenciaPrecio > ultima.Fecha)) ? new Precio(ultima.Precio, ultima.Moneda, ultima.Fecha)
            : vinculo?.Precio is { } lista ? new Precio(lista, vinculo.MonedaPrecio, vinculo.VigenciaPrecio) : null;

    /// <param name="proveedorId">null: la última a cada proveedor.</param>
    private async Task<Dictionary<(Guid Articulo, Guid Proveedor), UltimaCompra>> UltimasComprasAsync(IReadOnlyCollection<Guid> articulos, Guid? proveedorId, CancellationToken ct) =>
        (await contexto.ItemsCompra.AsNoTracking()
            .Where(i => i.ArticuloId != null && articulos.Contains(i.ArticuloId.Value) && i.Comprobante!.Tipo == TipoCompra.Factura && !i.Comprobante.Anulado
                && (proveedorId == null || i.Comprobante.ProveedorId == proveedorId))
            .Select(i => new { Id = i.ArticuloId!.Value, i.PrecioUnitario, i.Comprobante!.ProveedorId, i.Comprobante.Moneda, i.Comprobante.Fecha, i.Comprobante.RegistradoEn })
            .ToListAsync(ct))
        .GroupBy(x => (x.Id, x.ProveedorId))
        .ToDictionary(g => g.Key, g => g.OrderBy(x => x.Fecha).ThenBy(x => x.RegistradoEn).Select(x => new UltimaCompra(x.PrecioUnitario, x.Moneda, x.Fecha)).Last());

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
            consulta = consulta.Where(c => (f.PorEntrega ? c.FechaEntrega : c.Fecha) >= desde);
        }

        if (f.Hasta is { } hasta)
        {
            consulta = consulta.Where(c => (f.PorEntrega ? c.FechaEntrega : c.Fecha) <= hasta);
        }

        if (f.NumeroDesde is { } numeroDesde)
        {
            consulta = consulta.Where(c => c.Numero >= numeroDesde);
        }

        if (f.NumeroHasta is { } numeroHasta)
        {
            consulta = consulta.Where(c => c.Numero <= numeroHasta);
        }

        if (f.DepositoId is { } deposito)
        {
            consulta = consulta.Where(c => c.DepositoId == deposito);
        }

        if (!string.IsNullOrWhiteSpace(f.Usuario))
        {
            var parte = Busqueda.Contiene(f.Usuario.Trim());
            consulta = consulta.Where(c => EF.Functions.ILike(c.Usuario, parte, "\\"));
        }

        if (!string.IsNullOrWhiteSpace(f.CodigoArticulo))
        {
            var codigo = f.CodigoArticulo.Trim();
            consulta = consulta.Where(c => c.Items.Any(i => i.Codigo == codigo));
        }

        // Todas las palabras, en el mismo renglón.
        if (Palabras(f.Articulo).ToList() is { Count: > 0 } palabras)
        {
            var renglones = contexto.ItemsCompra.AsQueryable();
            foreach (var palabra in palabras)
            {
                var patron = Busqueda.Contiene(palabra);
                renglones = renglones.Where(i => EF.Functions.ILike(i.Descripcion, patron, "\\"));
            }

            consulta = consulta.Where(c => renglones.Any(i => i.ComprobanteId == c.Id));
        }

        if (f.Marca is not null || f.Rubro is not null)
        {
            consulta = consulta.Where(c => c.Items.Any(i => contexto.Articulos.Any(a => a.Id == i.ArticuloId
                && (f.Marca == null || a.MarcaId == f.Marca) && (f.Rubro == null || a.RubroId == f.Rubro))));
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
            consulta = consulta.Where(c => c.Anulado || c.Items.Any(i => i.CantidadRecibida < i.Cantidad)); // las anuladas, solo si se pidieron
        }

        if (!string.IsNullOrWhiteSpace(f.Texto))
        {
            var texto = f.Texto.Trim();
            var patron = Busqueda.Contiene(texto);
            var numero = f.Tipo != nameof(TipoCompra.OrdenCompra) && long.TryParse(texto, out var n) ? n : -1; // las órdenes tienen su campo de número
            consulta = consulta.Where(c => EF.Functions.ILike(c.RazonSocial, patron, "\\") || c.ProveedorCodigo == texto || c.Numero == numero);
        }

        var filas = await consulta.OrderByDescending(c => c.Fecha).ThenByDescending(c => c.RegistradoEn).Take(1000).Include(c => c.Items).ToListAsync(ct);
        var depositos = await contexto.Depositos.AsNoTracking().ToDictionaryAsync(d => d.Id, d => d.Nombre, ct);
        var proveedores = filas.Select(c => c.ProveedorId).Distinct().ToList();
        var telefonos = await contexto.Proveedores.AsNoTracking().Where(p => proveedores.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Telefono, ct);
        return filas.Select(c => new CompraResumenDto(c.Id, c.Tipo.ToString(), c.Tipo.Nombre(), c.NumeroCompleto, c.Fecha, c.Tipo == TipoCompra.OrdenCompra ? c.FechaEntrega : c.FechaVencimiento,
            c.ProveedorCodigo, c.RazonSocial, c.ClaseComprobante, c.Moneda.ToString(), c.Neto + c.Exento, c.Iva, c.Total, CalculadoraComprobante.Redondear(c.Total * c.Cambio), Estado(c), c.Usuario,
            telefonos.GetValueOrDefault(c.ProveedorId), depositos.GetValueOrDefault(c.DepositoId), Pendiente(c), c.Observaciones)).ToList();
    }

    public async Task<CompraDto?> ObtenerAsync(Guid id, CancellationToken ct = default) =>
        await contexto.Compras.AsNoTracking().Visibles(modoActual.Modo).Include(c => c.Items).FirstOrDefaultAsync(c => c.Id == id, ct) is { } c ? ADto(c) : null;

    /// <summary>El número que va a llevar la próxima orden de compra (se confirma al grabar).</summary>
    public async Task<string> ProximaOrdenAsync(CancellationToken ct = default)
    {
        var ultimo = await contexto.Compras.Where(c => c.Tipo == TipoCompra.OrdenCompra && c.Circuito == Circuito.Blanco).MaxAsync(c => (long?)c.Numero, ct) ?? 0;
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

    /// <summary>De una orden, qué parte del total (en pesos, con IVA) falta llegar.</summary>
    private static decimal Pendiente(ComprobanteCompra c)
    {
        if (c.Tipo != TipoCompra.OrdenCompra || c.Anulado)
        {
            return 0;
        }

        decimal Importe(Func<ItemCompra, decimal> cantidad) => c.Items.Sum(i => cantidad(i) * i.PrecioUnitario * (1 - i.Bonificacion / 100m) * (1 + i.PorcentajeIva / 100m));
        var pedido = Importe(i => i.Cantidad);
        return pedido == 0 ? 0 : CalculadoraComprobante.Redondear(c.Total * c.Cambio * Importe(i => i.Pendiente) / pedido);
    }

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
        var ultimas = proveedorId is null ? [] : await UltimasComprasAsync(ids, proveedorId, ct);
        var vinculos = proveedorId is null ? []
            : await contexto.ArticulosProveedor.AsNoTracking().Where(v => v.ProveedorId == proveedorId && ids.Contains(v.ArticuloId)).ToDictionaryAsync(v => v.ArticuloId, ct);
        return articulos.Select(a =>
        {
            var hay = stock.GetValueOrDefault(a.Id);
            var pedido = comprometido.GetValueOrDefault(a.Id);
            var llega = porRecibir.GetValueOrDefault(a.Id);
            var ultima = ultimas.GetValueOrDefault((a.Id, proveedorId ?? Guid.Empty));
            var vinculo = vinculos.GetValueOrDefault(a.Id);
            var precio = PrecioDe(vinculo, ultima);
            return new ArticuloCompraDto(a.Id, a.Codigo, a.Descripcion, a.Marca?.Nombre, a.Costo, a.MonedaCosto.ToString(), a.AlicuotaIva.Porcentaje(), hay, a.StockMinimo, pedido, llega,
                ultima?.Precio, ultima?.Moneda.ToString(), ultima?.Fecha, a.Reponer(hay - pedido + llega), a.Rubro?.Nombre, a.StockOptimo, a.StockMaximo,
                vinculo?.CodigoArticulo, precio?.Valor, precio?.Moneda.ToString(), precio?.Vigencia);
        }).ToList();
    }
}

internal static class ExtensionesCompras
{
    public static IQueryable<ComprobanteCompra> Visibles(this IQueryable<ComprobanteCompra> compras, ModoTrabajo modo) => modo switch
    {
        ModoTrabajo.Blanco => compras.Where(c => c.Circuito == Circuito.Blanco),
        // Las órdenes se hacen solo en blanco, pero la mercadería puede llegar con un comprobante de los dos modos.
        ModoTrabajo.Negro => compras.Where(c => c.Circuito == Circuito.Negro || c.Tipo == TipoCompra.OrdenCompra),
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
