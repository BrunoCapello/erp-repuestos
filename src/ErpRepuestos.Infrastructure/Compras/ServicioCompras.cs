using ErpRepuestos.Contratos.Compras;
using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Domain.Compras;
using ErpRepuestos.Domain.Inventario;
using ErpRepuestos.Domain.Ventas;
using ErpRepuestos.Infrastructure.Articulos;
using ErpRepuestos.Infrastructure.Auditoria;
using ErpRepuestos.Infrastructure.Comun;
using ErpRepuestos.Infrastructure.Inventario;
using ErpRepuestos.Infrastructure.Persistencia;
using ErpRepuestos.Infrastructure.Tesoreria;
using ErpRepuestos.Infrastructure.Ventas;
using Microsoft.EntityFrameworkCore;

namespace ErpRepuestos.Infrastructure.Compras;

/// <summary>
/// Graba y anula órdenes de compra y comprobantes de proveedores. La factura entra la mercadería, recalcula el costo
/// promedio, cambia el costo de los artículos marcados y deja la deuda en la cuenta del proveedor.
/// </summary>
public sealed class ServicioCompras(
    ErpDbContext contexto, ServicioTablaPrecios precios, IUsuarioActual usuario, IModoActual modoActual, OpcionesVentas opciones, TimeProvider reloj)
{
    private DateOnly Hoy => DateOnly.FromDateTime(reloj.GetLocalNow().DateTime);

    public async Task<Resultado<CompraDto>> GrabarAsync(NuevaCompraDto d, CancellationToken ct = default)
    {
        if (modoActual.Modo == ModoTrabajo.Gris)
        {
            return Mal("modo", "En modo gris no se cargan compras: solo se consultan.");
        }

        var circuito = modoActual.Modo == ModoTrabajo.Negro ? Circuito.Negro : Circuito.Blanco;
        if (!Enum.TryParse<TipoCompra>(d.Tipo, ignoreCase: false, out var tipo) || !Enum.IsDefined(tipo))
        {
            return Mal("tipo", "El tipo tiene que ser OrdenCompra, Factura, NotaCredito o NotaDebito.");
        }

        var esOrden = tipo == TipoCompra.OrdenCompra;
        if (esOrden && circuito == Circuito.Negro)
        {
            return Mal("modo", "Las órdenes de compra se hacen en modo blanco.");
        }

        if (Validar(d, tipo) is { } error)
        {
            return error;
        }

        var proveedor = await contexto.Proveedores.AsNoTracking().FirstOrDefaultAsync(p => p.Id == d.ProveedorId, ct);
        if (proveedor is not { Activo: true })
        {
            return Mal("proveedorId", proveedor is null ? "Elegí el proveedor." : "El proveedor está dado de baja.");
        }

        var depositos = contexto.Depositos.Where(x => x.Activo);
        var depositoId = d.DepositoId ?? await depositos.OrderByDescending(x => x.Principal).ThenBy(x => x.Nombre).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
        if (depositoId is null || !await depositos.AnyAsync(x => x.Id == depositoId, ct))
        {
            return Mal("depositoId", "Elegí un depósito.");
        }

        if (d.ComprobanteAsociadoId is { } asociado
            && !await contexto.Compras.AnyAsync(c => c.Id == asociado && c.ProveedorId == proveedor.Id && c.Circuito == circuito && c.Tipo == TipoCompra.Factura, ct))
        {
            return Mal("comprobanteAsociadoId", "La factura asociada no existe o es de otro proveedor.");
        }

        var letra = esOrden ? "X" : d.Letra!.Trim().ToUpperInvariant();
        var fecha = d.Fecha ?? Hoy;
        var moneda = Enum.Parse<Moneda>(d.Moneda);
        var mueveStock = d.MueveStock && tipo is (TipoCompra.Factura or TipoCompra.NotaCredito);
        var discrimina = CalculadoraCompra.DiscriminaIva(circuito, letra);
        var compra = new ComprobanteCompra
        {
            Circuito = circuito,
            Tipo = tipo,
            Letra = letra,
            PuntoVenta = esOrden ? 0 : d.PuntoVenta!.Value,
            Numero = esOrden ? 0 : d.Numero!.Value,
            Fecha = fecha,
            FechaRecepcion = esOrden ? null : d.FechaRecepcion ?? Hoy,
            FechaVencimiento = esOrden ? null : d.FechaVencimiento ?? (d.CuentaCorriente ? fecha.AddDays(proveedor.DiasVencimiento ?? opciones.DiasVencimiento) : fecha),
            FechaEntrega = esOrden ? d.FechaEntrega : null,
            FechaImputable = esOrden ? null : d.FechaImputable ?? fecha,
            RegistradoEn = reloj.GetUtcNow(),
            Usuario = usuario.Nombre,
            ProveedorId = proveedor.Id,
            ProveedorCodigo = proveedor.Codigo,
            RazonSocial = proveedor.RazonSocial,
            Cuit = proveedor.Cuit,
            CondicionIva = proveedor.CondicionIva,
            DepositoId = depositoId.Value,
            Atencion = LectorPagos.Texto(d.Atencion, 100),
            CuentaCorriente = d.CuentaCorriente,
            ClaseComprobante = LectorPagos.Texto(d.ClaseComprobante, 100),
            CuentaContable = LectorPagos.Texto(d.CuentaContable, 100),
            Transporte = LectorPagos.Texto(d.Transporte, 100),
            Moneda = moneda,
            Cotizacion = moneda == Moneda.Dolares ? d.Cotizacion : null,
            MueveStock = mueveStock,
            DescuentoPorcentaje = d.DescuentoPorcentaje,
            ImpuestosInternos = d.ImpuestosInternos,
            PercepcionIva = d.PercepcionIva,
            PercepcionIibb = d.PercepcionIibb,
            Otros = d.Otros,
            ComprobanteAsociadoId = d.ComprobanteAsociadoId,
            Observaciones = LectorPagos.Texto(d.Observaciones, 1000),
        };

        await using var transaccion = await contexto.Database.BeginTransactionAsync(ct);

        // Los artículos quedan bloqueados: el costo y el promedio se calculan sobre lo último, siempre en el mismo orden.
        var ids = d.Items.Select(i => i.ArticuloId).OfType<Guid>().Distinct().Order().ToArray();
        await contexto.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM articulos WHERE id = ANY({ids}) ORDER BY id FOR UPDATE", ct);
        var articulos = await contexto.Articulos.Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id, ct);
        var tabla = await precios.ObtenerAsync(ct);
        if (Renglones(d, compra, articulos, tabla, discrimina) is { } errorItems)
        {
            return Mal("items", errorItems);
        }

        var totales = CalculadoraCompra.Calcular(discrimina, compra.Items.Select(i => new RenglonCompra(i.Cantidad, i.PrecioUnitario, i.Bonificacion, i.PorcentajeIva)).ToList(),
            d.DescuentoPorcentaje, d.ImpuestosInternos + d.PercepcionIva + d.PercepcionIibb + d.Otros);
        (compra.Neto, compra.Exento, compra.Iva, compra.Total) = (totales.Neto, totales.Exento, totales.Iva, totales.Total);
        if (tipo == TipoCompra.NotaCredito ? compra.Total >= 0 : compra.Total < 0 || (!esOrden && compra.Total == 0))
        {
            return Mal("items", tipo == TipoCompra.NotaCredito ? "En una nota de crédito el total tiene que quedar en negativo." : "El total tiene que ser mayor a cero.");
        }

        compra.ImporteCuentaCorriente = esOrden ? 0 : CalculadoraComprobante.Redondear(compra.Total * compra.Cambio);
        if (esOrden)
        {
            await contexto.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtext({"orden-compra" + circuito}))", ct);
            compra.Numero = 1 + (await contexto.Compras.Where(c => c.Tipo == tipo && c.Circuito == circuito).MaxAsync(c => (long?)c.Numero, ct) ?? 0);
        }
        else
        {
            await contexto.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM proveedores WHERE id = {proveedor.Id} FOR UPDATE", ct);
            if (await contexto.Compras.AnyAsync(c => c.ProveedorId == proveedor.Id && c.Circuito == circuito && c.Tipo == tipo && c.Letra == letra
                && c.PuntoVenta == compra.PuntoVenta && c.Numero == compra.Numero && !c.Anulado, ct))
            {
                return Mal("numero", $"{compra.NumeroCompleto} de {proveedor.RazonSocial} ya está cargado.");
            }
        }

        contexto.Compras.Add(compra);
        if (tipo == TipoCompra.Factura && await RecibirOrdenesAsync(compra, +1, ct) is { } errorOrden)
        {
            return Mal("items", errorOrden);
        }

        await VincularAsync(proveedor.Id, d.Items, ids, todos: tipo == TipoCompra.Factura && mueveStock, ct);

        if (mueveStock && await MoverAsync(compra, articulos, anula: false, ct) is { } errorStock)
        {
            return Mal("items", errorStock);
        }

        if (tipo == TipoCompra.Factura)
        {
            foreach (var i in compra.Items.Where(i => i is { ActualizaCosto: true, ArticuloId: not null }))
            {
                var articulo = articulos[i.ArticuloId!.Value];
                var costo = articulo.MonedaCosto == Moneda.Pesos ? i.CostoPesos
                    : moneda == Moneda.Dolares ? i.CostoPesos / compra.Cambio
                    : tabla.CotizacionDolar > 0 ? i.CostoPesos / tabla.CotizacionDolar : 0;
                if (costo <= 0)
                {
                    return Mal("items", $"{i.Codigo}: el costo está en dólares y no hay cotización cargada para pasarlo.");
                }

                articulo.Costo = Math.Round(costo, 4, MidpointRounding.AwayFromZero);
                articulo.MarcarCambioDeCosto(reloj.GetUtcNow());
            }
        }

        await contexto.SaveChangesAsync(ct);
        await transaccion.CommitAsync(ct);
        return Resultado<CompraDto>.Ok(ConsultasCompras.ADto(compra));
    }

    /// <summary>
    /// La orden de compra deja de esperar lo que falta. Una factura o nota se da vuelta: el stock, el promedio, la orden y la
    /// deuda vuelven atrás; el costo que se haya actualizado queda como está.
    /// </summary>
    public async Task<Resultado<CompraDto>> AnularAsync(Guid id, string? motivo, CancellationToken ct = default)
    {
        if (LectorPagos.Texto(motivo, 300) is not { } texto)
        {
            return Mal("motivo", "Cargá el motivo de la anulación.");
        }

        await using var transaccion = await contexto.Database.BeginTransactionAsync(ct);
        await contexto.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM comprobantes_compra WHERE id = {id} FOR UPDATE", ct);
        var compra = await contexto.Compras.Visibles(modoActual.Modo).Include(c => c.Items).FirstOrDefaultAsync(c => c.Id == id, ct);
        if (compra is null)
        {
            return Resultado<CompraDto>.NoEncontrado();
        }

        if (modoActual.Modo == ModoTrabajo.Gris)
        {
            return Mal("modo", "En modo gris no se anula: solo se consulta.");
        }

        if (compra.Anulado)
        {
            return Mal("id", "Ya estaba anulado.");
        }

        if (compra.Tipo == TipoCompra.OrdenCompra && modoActual.Modo == ModoTrabajo.Negro)
        {
            return Mal("modo", "Las órdenes de compra se anulan en modo blanco.");
        }

        if (compra.Tipo == TipoCompra.OrdenCompra && compra.Items.All(i => i.Pendiente == 0))
        {
            return Mal("id", "La orden ya se recibió entera: no queda nada por anular.");
        }

        if (await contexto.Compras.AnyAsync(c => c.ComprobanteAsociadoId == id && !c.Anulado, ct))
        {
            return Mal("id", "Tiene una nota de crédito o de débito: anulá primero la nota.");
        }

        if (compra.Tipo == TipoCompra.Factura)
        {
            await RecibirOrdenesAsync(compra, -1, ct);
        }

        if (compra.MueveStock)
        {
            var ids = compra.Items.Select(i => i.ArticuloId).OfType<Guid>().Distinct().Order().ToArray();
            await contexto.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM articulos WHERE id = ANY({ids}) ORDER BY id FOR UPDATE", ct);
            var articulos = await contexto.Articulos.Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id, ct);
            if (await MoverAsync(compra, articulos, anula: true, ct) is { } error)
            {
                return Mal("id", error);
            }
        }

        // El proveedor queda bloqueado: un pago que se esté grabando espera a que esto termine, y al revés.
        // Va después de los artículos, en el mismo orden que al grabar.
        await contexto.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM proveedores WHERE id = {compra.ProveedorId} FOR UPDATE", ct);
        if (await contexto.AplicacionesPago.AnyAsync(a => a.CompraId == id && !a.Pago!.Anulado, ct))
        {
            return Mal("id", "Ya está en un pago: anulá primero ese pago.");
        }

        compra.Anulado = true;
        compra.MotivoAnulacion = texto;
        compra.AnuladoPor = usuario.Nombre;
        compra.AnuladoEn = reloj.GetUtcNow();
        await contexto.SaveChangesAsync(ct);
        await transaccion.CommitAsync(ct);
        return Resultado<CompraDto>.Ok(ConsultasCompras.ADto(compra));
    }

    private Resultado<CompraDto>? Validar(NuevaCompraDto d, TipoCompra tipo)
    {
        if (d.Items is not { Count: > 0 and <= 500 })
        {
            return Mal("items", d.Items is { Count: > 500 } ? "Un comprobante admite hasta 500 renglones." : "Cargá al menos un renglón.");
        }

        if (tipo != TipoCompra.OrdenCompra)
        {
            if (d.Letra?.Trim().ToUpperInvariant() is not ("A" or "B" or "C" or "M"))
            {
                return Mal("letra", "La letra tiene que ser A, B, C o M.");
            }

            if (d.PuntoVenta is not (>= 0 and <= 99_999) || d.Numero is not (> 0 and <= 99_999_999))
            {
                return Mal("numero", "Cargá el punto de venta y el número que trae el comprobante.");
            }

            if (d.Fecha > Hoy)
            {
                return Mal("fecha", "La fecha del comprobante no puede ser futura.");
            }
        }

        if (d.FechaVencimiento < (d.Fecha ?? Hoy))
        {
            return Mal("fechaVencimiento", "El vencimiento no puede ser anterior a la fecha.");
        }

        if (!Enum.TryParse<Moneda>(d.Moneda, ignoreCase: false, out var moneda) || !Enum.IsDefined(moneda))
        {
            return Mal("moneda", "La moneda tiene que ser Pesos o Dolares.");
        }

        if (moneda == Moneda.Dolares && d.Cotizacion is not > 0)
        {
            return Mal("cotizacion", "En dólares hace falta la cotización pactada.");
        }

        if (d.DescuentoPorcentaje is < 0 or > 100)
        {
            return Mal("descuentoPorcentaje", "El descuento va de 0 a 100 %.");
        }

        return new[] { d.ImpuestosInternos, d.PercepcionIva, d.PercepcionIibb, d.Otros }.Any(x => decimal.Round(x, 2) != x)
            ? Mal("percepcionIva", "Los importes admiten hasta 2 decimales.") : null;
    }

    private static string? Renglones(NuevaCompraDto d, ComprobanteCompra compra, Dictionary<Guid, Articulo> articulos, TablaPrecios tabla, bool discrimina)
    {
        foreach (var i in d.Items)
        {
            var articulo = i.ArticuloId is { } id ? articulos.GetValueOrDefault(id) : null;
            if (i.ArticuloId is not null && articulo is not { Activo: true })
            {
                return "Uno de los artículos no existe o está dado de baja.";
            }

            var descripcion = LectorPagos.Texto(articulo?.Descripcion ?? i.Descripcion, 200);
            if (descripcion is null)
            {
                return "Hay un renglón sin artículo ni descripción.";
            }

            var nombre = articulo is null ? descripcion : $"{articulo.Codigo} {descripcion}";
            if (compra.Tipo == TipoCompra.NotaCredito ? i.Cantidad >= 0 : i.Cantidad <= 0)
            {
                return compra.Tipo == TipoCompra.NotaCredito ? $"{nombre}: en una nota de crédito la cantidad va en negativo." : $"{nombre}: la cantidad tiene que ser mayor a cero.";
            }

            if (decimal.Round(i.Cantidad, 3) != i.Cantidad || i.PrecioUnitario < 0 || decimal.Round(i.PrecioUnitario, 4) != i.PrecioUnitario)
            {
                return $"{nombre}: la cantidad admite 3 decimales y el precio, positivo, hasta 4.";
            }

            if (i.CodigoOrigen?.Trim().Length > ArticuloProveedor.LargoMaximoCodigo)
            {
                return $"{nombre}: el código de origen admite hasta {ArticuloProveedor.LargoMaximoCodigo} letras.";
            }

            if (i.Bonificacion is < 0 or > 100)
            {
                return $"{nombre}: la bonificación va de 0 a 100 %.";
            }

            var iva = i.PorcentajeIva ?? articulo?.AlicuotaIva.Porcentaje() ?? 21m;
            if (!CalculadoraCompra.Alicuotas.Contains(iva))
            {
                return $"{nombre}: el IVA tiene que ser 21, 10,5, 27 o 0 %.";
            }

            compra.Items.Add(new ItemCompra
            {
                Linea = compra.Items.Count + 1,
                ArticuloId = articulo?.Id,
                Codigo = articulo?.Codigo,
                Descripcion = descripcion,
                Cantidad = i.Cantidad,
                PrecioUnitario = i.PrecioUnitario,
                PrecioAnterior = articulo is null ? null : Math.Round(tabla.CostoEnPesos(articulo) / compra.Cambio, 4),
                Bonificacion = i.Bonificacion,
                PorcentajeIva = discrimina ? iva : 0,
                Total = CalculadoraComprobante.Redondear(i.Cantidad * i.PrecioUnitario * (1 - i.Bonificacion / 100m)),
                ActualizaCosto = i.ActualizaCosto && articulo is not null,
                CostoPesos = Math.Round(i.PrecioUnitario * (1 - i.Bonificacion / 100m) * (1 - compra.DescuentoPorcentaje / 100m) * compra.Cambio, 4, MidpointRounding.AwayFromZero),
                ItemOrdenId = i.ItemOrdenId,
            });
        }

        return null;
    }

    /// <summary>
    /// Lo que se le compra a un proveedor queda en la solapa Proveedores del artículo, con el código de origen que traía el
    /// papel. Uno que ya estaba cargado no se pisa: se cambia desde la ficha.
    /// </summary>
    /// <param name="todos">false: solo los renglones que traen un código para guardar.</param>
    private async Task VincularAsync(Guid proveedorId, IReadOnlyList<NuevoItemCompraDto> items, Guid[] ids, bool todos, CancellationToken ct)
    {
        var codigos = items.Where(i => i.ArticuloId is not null && !string.IsNullOrWhiteSpace(i.CodigoOrigen))
            .GroupBy(i => i.ArticuloId!.Value).ToDictionary(g => g.Key, g => g.First().CodigoOrigen!.Trim());
        var vinculos = await contexto.ArticulosProveedor.Where(v => v.ProveedorId == proveedorId && ids.Contains(v.ArticuloId)).ToDictionaryAsync(v => v.ArticuloId, ct);
        foreach (var id in ids)
        {
            var codigo = codigos.GetValueOrDefault(id);
            if (!vinculos.TryGetValue(id, out var vinculo))
            {
                if (todos || codigo is not null)
                {
                    contexto.ArticulosProveedor.Add(new ArticuloProveedor { ArticuloId = id, ProveedorId = proveedorId, CodigoArticulo = codigo });
                }
            }
            else if (string.IsNullOrWhiteSpace(vinculo.CodigoArticulo))
            {
                vinculo.CodigoArticulo = codigo;
            }
        }
    }

    /// <summary>Anota en la orden de compra lo que llega con la factura (o lo saca, si se anula).</summary>
    private async Task<string?> RecibirOrdenesAsync(ComprobanteCompra factura, int signo, CancellationToken ct)
    {
        var ids = factura.Items.Select(i => i.ItemOrdenId).OfType<long>().Distinct().Order().ToArray();
        if (ids.Length == 0)
        {
            return null;
        }

        await contexto.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM items_compra WHERE id = ANY({ids}) ORDER BY id FOR UPDATE", ct);
        var pedidos = await contexto.ItemsCompra.Include(i => i.Comprobante).Where(i => ids.Contains(i.Id)).ToDictionaryAsync(i => i.Id, ct);
        foreach (var item in factura.Items.Where(i => i.ItemOrdenId is not null))
        {
            if (!pedidos.TryGetValue(item.ItemOrdenId!.Value, out var pedido) || pedido.Comprobante is not { Tipo: TipoCompra.OrdenCompra } orden
                || orden.ProveedorId != factura.ProveedorId || pedido.ArticuloId != item.ArticuloId)
            {
                return $"{item.Codigo} {item.Descripcion}: no corresponde a esa orden de compra.";
            }

            if (signo > 0 && (orden.Anulado || pedido.Pendiente == 0))
            {
                return $"{item.Codigo} {item.Descripcion}: la {orden.NumeroCompleto} ya no lo espera. Volvé a traer la orden.";
            }

            // Si llega de más, se recibe igual: la orden queda completa.
            pedido.CantidadRecibida = Math.Max(0, pedido.CantidadRecibida + signo * item.Cantidad);
        }

        return null;
    }

    private async Task<string?> MoverAsync(ComprobanteCompra compra, Dictionary<Guid, Articulo> articulos, bool anula, CancellationToken ct)
    {
        var stock = await contexto.StockTotalAsync(articulos.Keys, ct);
        foreach (var grupo in compra.Items.Where(i => i.ArticuloId is not null).GroupBy(i => i.ArticuloId!.Value).OrderBy(g => g.Key))
        {
            var articulo = articulos[grupo.Key];
            var unidades = grupo.Sum(i => i.Cantidad);
            var costo = grupo.Sum(i => i.Cantidad * i.CostoPesos) / unidades;
            var cantidad = anula ? -unidades : unidades;
            if (await contexto.MoverStockAsync(articulo, new MovimientoStock
                {
                    ArticuloId = articulo.Id,
                    DepositoId = compra.DepositoId,
                    Fecha = anula ? Hoy : compra.FechaRecepcion ?? compra.Fecha,
                    RegistradoEn = reloj.GetUtcNow(),
                    Usuario = usuario.Nombre,
                    Motivo = anula ? MotivoMovimientoStock.AnulacionCompra : compra.Tipo == TipoCompra.NotaCredito ? MotivoMovimientoStock.DevolucionCompra : MotivoMovimientoStock.Compra,
                    Cantidad = cantidad,
                    CostoUnitario = Math.Round(costo, 4),
                    CompraId = compra.Id,
                }, ct) is { } error)
            {
                return error;
            }

            // El promedio solo cambia con las compras: lo que se devuelve sale al promedio que había.
            if (compra.Tipo == TipoCompra.Factura)
            {
                articulo.CostoPromedio = CalculadoraCompra.Promedio(stock.GetValueOrDefault(articulo.Id), articulo.CostoPromedio, cantidad, costo);
            }
        }

        return null;
    }

    private static Resultado<CompraDto> Mal(string campo, string mensaje) => Resultado<CompraDto>.Invalido(campo, mensaje);
}
