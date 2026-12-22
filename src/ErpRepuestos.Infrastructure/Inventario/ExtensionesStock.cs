using System.Globalization;
using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Domain.Compras;
using ErpRepuestos.Domain.Inventario;
using ErpRepuestos.Domain.Ventas;
using ErpRepuestos.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace ErpRepuestos.Infrastructure.Inventario;

/// <summary>Lo que comparten las ventas y las compras sobre el stock.</summary>
internal static class ExtensionesStock
{
    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-AR");

    /// <summary>Mueve el stock con su fila bloqueada y deja el movimiento. Hay que estar dentro de una transacción.</summary>
    /// <param name="movimiento">Con la cantidad (positiva entra, negativa sale); el tipo y los stocks se completan acá.</param>
    /// <returns>El error si quedaría negativo y el artículo no lo permite.</returns>
    public static async Task<string?> MoverStockAsync(this ErpDbContext contexto, Articulo articulo, MovimientoStock movimiento, CancellationToken ct)
    {
        await contexto.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO stock_depositos (articulo_id, deposito_id, cantidad) VALUES ({articulo.Id}, {movimiento.DepositoId}, 0) ON CONFLICT DO NOTHING", ct);
        var stock = await contexto.Stock
            .FromSqlInterpolated($"SELECT *, xmin FROM stock_depositos WHERE articulo_id = {articulo.Id} AND deposito_id = {movimiento.DepositoId} FOR UPDATE")
            .SingleAsync(ct);
        movimiento.StockAnterior = stock.Cantidad;
        movimiento.StockNuevo = stock.Cantidad + movimiento.Cantidad;
        if (movimiento.StockNuevo < 0 && movimiento.Cantidad < 0 && !articulo.PermiteStockNegativo)
        {
            return $"{articulo.Codigo} {articulo.Descripcion}: hay {stock.Cantidad.ToString("0.###", Cultura)} en stock y este artículo no permite stock negativo.";
        }

        movimiento.Tipo = movimiento.Cantidad > 0 ? TipoMovimientoStock.Ingreso : TipoMovimientoStock.Egreso;
        stock.Cantidad = movimiento.StockNuevo;
        contexto.MovimientosStock.Add(movimiento);
        return null;
    }

    public static Task<Dictionary<Guid, decimal>> StockTotalAsync(this ErpDbContext contexto, IReadOnlyCollection<Guid> articulos, CancellationToken ct) =>
        contexto.Stock.AsNoTracking().Where(s => articulos.Contains(s.ArticuloId))
            .GroupBy(s => s.ArticuloId).Select(g => new { g.Key, Cantidad = g.Sum(s => s.Cantidad) }).ToDictionaryAsync(x => x.Key, x => x.Cantidad, ct);

    /// <summary>Comprometido: lo pedido en notas de pedido vigentes que todavía no se facturó.</summary>
    public static Task<Dictionary<Guid, decimal>> ComprometidoAsync(this ErpDbContext contexto, IReadOnlyCollection<Guid>? articulos, CancellationToken ct) =>
        contexto.Comprobantes.AsNoTracking()
            .Where(c => c.Tipo == TipoComprobante.NotaPedido && !c.Anulado)
            .SelectMany(c => c.Items)
            .Where(i => i.ArticuloId != null && (articulos == null || articulos.Contains(i.ArticuloId.Value)) && i.CantidadFacturada < i.Cantidad)
            .GroupBy(i => i.ArticuloId!.Value)
            .Select(g => new { g.Key, Cantidad = g.Sum(i => i.Cantidad - i.CantidadFacturada) })
            .ToDictionaryAsync(x => x.Key, x => x.Cantidad, ct);

    /// <summary>Ingreso pendiente: lo pedido en órdenes de compra vigentes que todavía no llegó.</summary>
    public static Task<Dictionary<Guid, decimal>> PorRecibirAsync(this ErpDbContext contexto, IReadOnlyCollection<Guid>? articulos, CancellationToken ct) =>
        contexto.ItemsCompra.AsNoTracking()
            .Where(i => i.Comprobante!.Tipo == TipoCompra.OrdenCompra && !i.Comprobante.Anulado && i.ArticuloId != null
                && (articulos == null || articulos.Contains(i.ArticuloId.Value)) && i.CantidadRecibida < i.Cantidad)
            .GroupBy(i => i.ArticuloId!.Value)
            .Select(g => new { g.Key, Cantidad = g.Sum(i => i.Cantidad - i.CantidadRecibida) })
            .ToDictionaryAsync(x => x.Key, x => x.Cantidad, ct);
}
