using ErpRepuestos.Contratos.Inventario;
using ErpRepuestos.Domain.Compras;
using ErpRepuestos.Domain.Inventario;
using ErpRepuestos.Infrastructure.Articulos;
using ErpRepuestos.Infrastructure.Auditoria;
using ErpRepuestos.Infrastructure.Comun;
using ErpRepuestos.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace ErpRepuestos.Infrastructure.Inventario;

/// <summary>
/// Consulta y ajustes manuales de stock. El stock vive en <see cref="StockDeposito"/> (uno por artículo y depósito)
/// y cada cambio queda en <see cref="MovimientoStock"/> con el stock anterior y el nuevo.
/// </summary>
public sealed class ServicioStock(ErpDbContext contexto, ServicioTablaPrecios precios, IUsuarioActual usuarioActual, TimeProvider reloj)
{
    public async Task<ConsultaStockDto> ConsultarAsync(FiltroStockDto filtro, CancellationToken ct = default)
    {
        var articulos = contexto.Articulos.AsNoTracking().Where(a => a.Activo);
        if (filtro.CodigoDesde is { } cd)
        {
            articulos = articulos.Where(a => a.CodigoNumero >= cd);
        }

        if (filtro.CodigoHasta is { } ch)
        {
            articulos = articulos.Where(a => a.CodigoNumero <= ch);
        }

        if (filtro.Marca is { } m)
        {
            articulos = articulos.Where(a => a.MarcaId == m);
        }

        if (filtro.Familia is { } f)
        {
            articulos = articulos.Where(a => a.FamiliaId == f);
        }

        if (filtro.Rubro is { } r)
        {
            articulos = articulos.Where(a => a.RubroId == r);
        }

        var deposito = filtro.Deposito;
        var fecha = filtro.Fecha is { } dia && dia < DateOnly.FromDateTime(reloj.GetLocalNow().DateTime) ? filtro.Fecha : null;
        (articulos, var orden) = await articulos.FiltrarPorTextoAsync(filtro.Texto, null, ct);
        var filas = orden.Aplicar(articulos).ThenBy(a => a.CodigoNumero).ThenBy(a => a.Codigo).Select(a => new
        {
            Articulo = a,
            Rubro = a.Rubro != null ? a.Rubro.Nombre : null,
            Stock = contexto.Stock
                .Where(s => s.ArticuloId == a.Id && (deposito == null || s.DepositoId == deposito))
                .Sum(s => (decimal?)s.Cantidad) ?? 0m,
        });
        if (fecha is not null)
        {
            // El stock de un día anterior es el de ahora menos todo lo que se movió después.
            filas = filas.Select(x => new
            {
                x.Articulo,
                x.Rubro,
                Stock = x.Stock - (contexto.MovimientosStock
                    .Where(m => m.ArticuloId == x.Articulo.Id && (deposito == null || m.DepositoId == deposito) && m.Fecha > fecha)
                    .Sum(m => (decimal?)m.Cantidad) ?? 0m),
            });
        }

        // Ninguno marcado = todos. Si se marcan los tres, también son todos.
        bool menor = filtro.MenorACero == true, igual = filtro.IgualACero == true, mayor = filtro.MayorACero == true;
        if (filtro.BajoMinimo == true)
        {
            filas = filas.Where(x => x.Articulo.StockMinimo > 0 && x.Stock < x.Articulo.StockMinimo);
        }
        else if (menor || igual || mayor)
        {
            filas = filas.Where(x => (menor && x.Stock < 0) || (igual && x.Stock == 0) || (mayor && x.Stock > 0));
        }

        var lista = await filas.ToListAsync(ct);
        var proveedores = await contexto.ProveedoresDeAsync(lista.Select(x => x.Articulo.Id).ToList(), ct);
        var tabla = await precios.ObtenerAsync(ct);
        var enTransito = await contexto.PorRecibirAsync(null, ct);
        var ultimas = filtro.Costo == "UltimaCompra" ? await UltimasComprasAsync(ct) : [];
        var items = lista.Select(x =>
            {
                var costo = Math.Round(ultimas.TryGetValue(x.Articulo.Id, out var pagado) ? pagado : tabla.CostoEnPesos(x.Articulo), 2, MidpointRounding.AwayFromZero);
                var proveedor = proveedores[x.Articulo.Id].DelTexto(filtro.Texto);
                return new StockArticuloDto(x.Articulo.Id, x.Articulo.Codigo, x.Articulo.Descripcion, x.Rubro, x.Stock, costo,
                    Math.Round(x.Stock * costo, 2, MidpointRounding.AwayFromZero), enTransito.GetValueOrDefault(x.Articulo.Id),
                    proveedor?.CodigoArticulo, proveedor?.RazonSocial, x.Articulo.StockMinimo);
            })
            .ToList();
        return new ConsultaStockDto(items, items.Sum(i => i.Valorizado), items.Count(i => i.CostoUnitario == 0),
            tabla.CotizacionDolar == 0 ? null : tabla.CotizacionDolar);
    }

    /// <summary>Costo en pesos de la última factura de compra de cada artículo, con sus descuentos.</summary>
    private async Task<Dictionary<Guid, decimal>> UltimasComprasAsync(CancellationToken ct) =>
        (await contexto.ItemsCompra.AsNoTracking()
            .Where(i => i.ArticuloId != null && i.Comprobante!.Tipo == TipoCompra.Factura && !i.Comprobante.Anulado)
            .Select(i => new { Id = i.ArticuloId!.Value, i.CostoPesos, i.Comprobante!.Fecha, i.Comprobante.RegistradoEn })
            .ToListAsync(ct))
        .GroupBy(i => i.Id)
        .ToDictionary(g => g.Key, g => g.OrderBy(i => i.Fecha).ThenBy(i => i.RegistradoEn).Last().CostoPesos);

    public async Task<StockArticuloDetalleDto?> DetalleAsync(Guid articuloId, CancellationToken ct = default)
    {
        var articulo = await contexto.Articulos.AsNoTracking()
            .Where(a => a.Id == articuloId)
            .Select(a => new { a.Id, a.Codigo, a.Descripcion, a.PermiteStockNegativo })
            .FirstOrDefaultAsync(ct);
        if (articulo is null)
        {
            return null;
        }

        var cantidades = await contexto.Stock.AsNoTracking()
            .Where(s => s.ArticuloId == articuloId)
            .ToDictionaryAsync(s => s.DepositoId, s => s.Cantidad, ct);
        var conStock = cantidades.Keys.ToList();
        var depositos = await contexto.Depositos.AsNoTracking()
            .Where(d => d.Activo || conStock.Contains(d.Id))
            .OrderBy(d => d.Nombre)
            .Select(d => new { d.Id, d.Nombre })
            .ToListAsync(ct);
        var porDeposito = depositos
            .Select(d => new StockEnDepositoDto(d.Id, d.Nombre, cantidades.GetValueOrDefault(d.Id)))
            .ToList();
        return new StockArticuloDetalleDto(articulo.Id, articulo.Codigo, articulo.Descripcion, articulo.PermiteStockNegativo,
            porDeposito, porDeposito.Sum(d => d.Cantidad));
    }

    public async Task<IReadOnlyList<MovimientoStockDto>> MovimientosAsync(Guid articuloId, int cantidad = 50, CancellationToken ct = default) =>
        await contexto.MovimientosStock.AsNoTracking()
            .Where(m => m.ArticuloId == articuloId)
            .OrderByDescending(m => m.Id)
            .Take(Math.Clamp(cantidad, 1, 500))
            .Join(contexto.Depositos, m => m.DepositoId, d => d.Id, (m, d) => new MovimientoStockDto(
                m.Id, m.Fecha, m.RegistradoEn, m.Usuario, d.Nombre, m.Tipo.ToString(), m.Motivo.ToString(),
                m.Cantidad, m.StockAnterior, m.StockNuevo, m.Observaciones, m.CostoUnitario))
            .ToListAsync(ct);

    public async Task<Resultado<StockArticuloDetalleDto>> AjustarAsync(NuevoAjusteStockDto pedido, CancellationToken ct = default)
    {
        if (!Enum.TryParse<TipoMovimientoStock>(pedido.Tipo, ignoreCase: false, out var tipo) || !Enum.IsDefined(tipo))
        {
            return Resultado<StockArticuloDetalleDto>.Invalido("tipo", "El tipo tiene que ser Ingreso, Egreso o Conteo.");
        }

        if (!Enum.TryParse<MotivoMovimientoStock>(pedido.Motivo, ignoreCase: false, out var motivo) || !Enum.IsDefined(motivo))
        {
            return Resultado<StockArticuloDetalleDto>.Invalido("motivo", "Elegí el motivo del ajuste.");
        }

        if (tipo == TipoMovimientoStock.Conteo ? pedido.Cantidad < 0 : pedido.Cantidad <= 0)
        {
            return Resultado<StockArticuloDetalleDto>.Invalido("cantidad", tipo == TipoMovimientoStock.Conteo
                ? "La cantidad contada no puede ser negativa."
                : "La cantidad tiene que ser mayor a cero.");
        }

        if (decimal.Round(pedido.Cantidad, 3) != pedido.Cantidad || pedido.Cantidad > 1_000_000_000)
        {
            return Resultado<StockArticuloDetalleDto>.Invalido("cantidad", "La cantidad admite hasta 3 decimales.");
        }

        var observaciones = string.IsNullOrWhiteSpace(pedido.Observaciones) ? null : pedido.Observaciones.Trim();
        if (observaciones?.Length > 500)
        {
            return Resultado<StockArticuloDetalleDto>.Invalido("observaciones", "Las observaciones admiten hasta 500 caracteres.");
        }

        var articulo = await contexto.Articulos.AsNoTracking()
            .Where(a => a.Id == pedido.ArticuloId)
            .FirstOrDefaultAsync(ct);
        if (articulo is null)
        {
            return Resultado<StockArticuloDetalleDto>.NoEncontrado();
        }

        if (!articulo.Activo)
        {
            return Resultado<StockArticuloDetalleDto>.Invalido("articuloId", "El artículo está dado de baja.");
        }

        if (!await contexto.Depositos.AnyAsync(d => d.Id == pedido.DepositoId && d.Activo, ct))
        {
            return Resultado<StockArticuloDetalleDto>.Invalido("depositoId", "Elegí un depósito.");
        }

        var tabla = await precios.ObtenerAsync(ct);
        var costoUnitario = Math.Round(tabla.CostoEnPesos(articulo), 4, MidpointRounding.AwayFromZero);
        var fecha = pedido.Fecha ?? DateOnly.FromDateTime(reloj.GetLocalNow().DateTime);

        // La fila del stock se bloquea hasta terminar: si dos personas ajustan el mismo artículo a la vez,
        // la segunda espera y calcula sobre el stock que dejó la primera.
        await using (var transaccion = await contexto.Database.BeginTransactionAsync(ct))
        {
            await contexto.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO stock_depositos (articulo_id, deposito_id, cantidad) VALUES ({pedido.ArticuloId}, {pedido.DepositoId}, 0) ON CONFLICT DO NOTHING",
                ct);
            var stock = await contexto.Stock
                .FromSqlInterpolated($"SELECT *, xmin FROM stock_depositos WHERE articulo_id = {pedido.ArticuloId} AND deposito_id = {pedido.DepositoId} FOR UPDATE")
                .SingleAsync(ct);

            var anterior = stock.Cantidad;
            var nuevo = tipo switch
            {
                TipoMovimientoStock.Ingreso => anterior + pedido.Cantidad,
                TipoMovimientoStock.Egreso => anterior - pedido.Cantidad,
                _ => pedido.Cantidad,
            };

            if (nuevo == anterior)
            {
                return Resultado<StockArticuloDetalleDto>.Invalido("cantidad", "El stock contado es igual al actual: no hay nada que ajustar.");
            }

            if (nuevo < 0 && !articulo.PermiteStockNegativo)
            {
                return Resultado<StockArticuloDetalleDto>.Invalido("cantidad",
                    $"El stock quedaría en {nuevo:0.###} y este artículo no permite stock negativo.");
            }

            stock.Cantidad = nuevo;
            contexto.MovimientosStock.Add(new MovimientoStock
            {
                ArticuloId = pedido.ArticuloId,
                DepositoId = pedido.DepositoId,
                Fecha = fecha,
                RegistradoEn = reloj.GetUtcNow(),
                Usuario = usuarioActual.Nombre,
                Tipo = tipo,
                Motivo = motivo,
                Cantidad = nuevo - anterior,
                StockAnterior = anterior,
                StockNuevo = nuevo,
                CostoUnitario = costoUnitario,
                Observaciones = observaciones,
            });
            await contexto.SaveChangesAsync(ct);
            await transaccion.CommitAsync(ct);
        }

        contexto.ChangeTracker.Clear();
        return Resultado<StockArticuloDetalleDto>.Ok((await DetalleAsync(pedido.ArticuloId, ct))!);
    }
}
