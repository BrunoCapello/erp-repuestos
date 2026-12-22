using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Domain.Compras;
using ErpRepuestos.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace ErpRepuestos.Infrastructure.Articulos;

internal static class ConsultaProveedoresArticulo
{
    /// <summary>
    /// Los proveedores de cada artículo, primero el del último ingreso: ese es el que se muestra en las grillas.
    /// El ingreso sale de las facturas de compra que movieron stock y no se anularon.
    /// </summary>
    public static async Task<ILookup<Guid, ArticuloProveedorDto>> ProveedoresDeAsync(this ErpDbContext contexto, IReadOnlyCollection<Guid> articulos, CancellationToken ct = default)
    {
        var vinculos = await contexto.ArticulosProveedor.AsNoTracking()
            .Where(v => articulos.Contains(v.ArticuloId))
            .Select(v => new { v.ArticuloId, v.ProveedorId, v.Proveedor!.Codigo, v.Proveedor.RazonSocial, v.CodigoArticulo, v.UltimoIngresoAnterior, v.Precio, v.MonedaPrecio, v.VigenciaPrecio })
            .ToListAsync(ct);
        var ingresos = await contexto.ItemsCompra.AsNoTracking()
            .Where(i => i.ArticuloId != null && articulos.Contains(i.ArticuloId.Value)
                && i.Comprobante!.Tipo == TipoCompra.Factura && i.Comprobante.MueveStock && !i.Comprobante.Anulado)
            .GroupBy(i => new { ArticuloId = i.ArticuloId!.Value, i.Comprobante!.ProveedorId })
            .Select(g => new { g.Key, Fecha = g.Max(i => i.Comprobante!.FechaRecepcion ?? i.Comprobante.Fecha) })
            .ToDictionaryAsync(g => (g.Key.ArticuloId, g.Key.ProveedorId), g => (DateOnly?)g.Fecha, ct);

        return vinculos
            .Select(v =>
            {
                var compra = ingresos.GetValueOrDefault((v.ArticuloId, v.ProveedorId));
                var ultimo = compra is null || v.UltimoIngresoAnterior > compra ? v.UltimoIngresoAnterior : compra;
                return (v.ArticuloId, Dato: new ArticuloProveedorDto(v.ProveedorId, v.Codigo, v.RazonSocial, v.CodigoArticulo, ultimo, v.Precio, v.MonedaPrecio.ToString(), v.VigenciaPrecio));
            })
            .OrderByDescending(v => v.Dato.UltimoIngreso ?? DateOnly.MinValue).ThenBy(v => v.Dato.RazonSocial)
            .ToLookup(v => v.ArticuloId, v => v.Dato);
    }
}
