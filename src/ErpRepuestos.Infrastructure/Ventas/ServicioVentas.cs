using ErpRepuestos.Contratos.Articulos;
using System.Globalization;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Domain.Clientes;
using ErpRepuestos.Domain.Inventario;
using ErpRepuestos.Domain.Tesoreria;
using ErpRepuestos.Domain.Ventas;
using ErpRepuestos.Infrastructure.Arca;
using ErpRepuestos.Infrastructure.Articulos;
using ErpRepuestos.Infrastructure.Auditoria;
using ErpRepuestos.Infrastructure.Comun;
using ErpRepuestos.Infrastructure.Inventario;
using ErpRepuestos.Infrastructure.Persistencia;
using ErpRepuestos.Infrastructure.Tesoreria;
using Microsoft.EntityFrameworkCore;

namespace ErpRepuestos.Infrastructure.Ventas;

/// <summary>
/// Facturas, presupuestos y notas de crédito y débito: el precio de cada artículo para el cliente, el control de
/// descuentos, la numeración, el cobro y el movimiento de stock, todo en una sola transacción.
/// </summary>
public sealed class ServicioVentas(
    ErpDbContext contexto,
    ServicioTablaPrecios precios,
    IUsuarioActual usuarioActual,
    IModoActual modoActual,
    OpcionesVentas opciones,
    ServicioArca arca,
    TimeProvider reloj)
{
    public const int MaximoResultados = 100;

    private const decimal Tolerancia = 0.01m;

    /// <summary>Artículos activos por código propio, código de origen o descripción, con el precio para el cliente.</summary>
    public async Task<Resultado<BusquedaArticulosDto<ArticuloVentaDto>>> BuscarArticulosAsync(
        string? texto, Guid clienteId, Guid? depositoId = null, CancellationToken ct = default, ListaPrecio? lista = null)
    {
        var cliente = await contexto.Clientes.AsNoTracking().FirstOrDefaultAsync(c => c.Id == clienteId, ct);
        if (cliente is null)
        {
            return Resultado<BusquedaArticulosDto<ArticuloVentaDto>>.Invalido("clienteId", "Elegí el cliente primero.");
        }

        var (porCodigo, articulos) = await contexto.Articulos.AsNoTracking().Include(a => a.Marca).Include(a => a.Rubro).Include(a => a.Familia)
            .Where(a => a.Activo).BuscarAsync(texto, null, MaximoResultados, ct);
        return Resultado<BusquedaArticulosDto<ArticuloVentaDto>>.Ok(new(porCodigo, await ADtoVentaAsync(articulos, cliente, depositoId, ct, lista, texto)));
    }

    /// <summary>
    /// Un artículo por su código, con el precio para el cliente. Como en Artículos, primero el código exacto; si no
    /// está, el código de barras (así un lector puede usarse en la misma celda).
    /// </summary>
    public async Task<Resultado<ArticuloVentaDto>> ArticuloPorCodigoAsync(
        string codigo, Guid clienteId, Guid? depositoId = null, CancellationToken ct = default, ListaPrecio? lista = null)
    {
        var cliente = await contexto.Clientes.AsNoTracking().FirstOrDefaultAsync(c => c.Id == clienteId, ct);
        if (cliente is null)
        {
            return Resultado<ArticuloVentaDto>.Invalido("clienteId", "Elegí el cliente primero.");
        }

        var limpio = codigo.Trim();
        var activos = contexto.Articulos.AsNoTracking().Include(a => a.Marca).Include(a => a.Rubro).Include(a => a.Familia);
        var articulo = await activos
            .FirstOrDefaultAsync(a => a.Activo && a.Codigo == limpio, ct);
        if (articulo is null && CodigoValidoComoNumero(limpio, out var numero))
        {
            var mismos = await activos
                .Where(a => a.Activo && a.CodigoNumero == numero).Take(2).ToListAsync(ct);
            articulo = mismos.Count == 1 ? mismos[0] : null;
        }

        articulo ??= await activos.OrderBy(a => a.Codigo).FirstOrDefaultAsync(a => a.Activo && a.CodigoBarras == limpio, ct);

        if (articulo is null)
        {
            return Resultado<ArticuloVentaDto>.NoEncontrado();
        }

        return Resultado<ArticuloVentaDto>.Ok((await ADtoVentaAsync([articulo], cliente, depositoId, ct, lista))[0]);
    }

    public async Task<Resultado<ComprobanteDto>> ConfirmarAsync(NuevoComprobanteDto pedido, CancellationToken ct = default)
    {
        var circuito = modoActual.Modo switch
        {
            ModoTrabajo.Blanco => Circuito.Blanco,
            ModoTrabajo.Negro => Circuito.Negro,
            _ => (Circuito?)null,
        };
        if (circuito is null)
        {
            return Invalido("modo", "En modo gris no se hacen comprobantes: solo se consultan.");
        }

        if (!Enum.TryParse<TipoComprobante>(pedido.Tipo, ignoreCase: false, out var tipo) || !Enum.IsDefined(tipo))
        {
            return Invalido("tipo", "El tipo tiene que ser Factura, NotaCredito, NotaDebito, NotaPedido o Remito.");
        }

        if (tipo == TipoComprobante.NotaPedido && circuito != Circuito.Blanco)
        {
            return Invalido("modo", "Las notas de pedido se hacen en modo blanco.");
        }

        var cliente = await contexto.Clientes.AsNoTracking().FirstOrDefaultAsync(c => c.Id == pedido.ClienteId, ct);
        if (cliente is null)
        {
            return Invalido("clienteId", "Elegí el cliente.");
        }

        if (!cliente.Activo)
        {
            return Invalido("clienteId", "El cliente está dado de baja.");
        }

        if (pedido.Items is not { Count: > 0 })
        {
            return Invalido("items", "Cargá al menos un artículo.");
        }

        if (pedido.Items.Count > 500)
        {
            return Invalido("items", "Un comprobante admite hasta 500 renglones.");
        }

        if (pedido.DescuentoPorcentaje is < 0 or > 100)
        {
            return Invalido("descuentoPorcentaje", "El descuento tiene que estar entre 0 % y 100 %.");
        }

        if (pedido.DescuentoImporte < 0 || (pedido.DescuentoImporte > 0 && pedido.DescuentoPorcentaje != 0))
        {
            return Invalido("descuentoImporte", "El descuento va en % o en pesos, no los dos, y no puede ser negativo.");
        }

        var depositoId = pedido.DepositoId
            ?? await contexto.Depositos.Where(d => d.Activo).OrderByDescending(d => d.Principal).ThenBy(d => d.Nombre).Select(d => (Guid?)d.Id).FirstOrDefaultAsync(ct);
        if (depositoId is null || !await contexto.Depositos.AnyAsync(d => d.Id == depositoId && d.Activo, ct))
        {
            return Invalido("depositoId", "Elegí un depósito.");
        }

        Comprobante? asociado = null;
        if (pedido.ComprobanteAsociadoId is { } idAsociado)
        {
            asociado = await contexto.Comprobantes.AsNoTracking().FirstOrDefaultAsync(c => c.Id == idAsociado, ct);
            if (asociado is null || asociado.Circuito != circuito || asociado.ClienteId != cliente.Id)
            {
                return Invalido("comprobanteAsociadoId", "El comprobante asociado no existe o es de otro cliente.");
            }
        }

        ListaPrecio? lista = null;
        if (!string.IsNullOrWhiteSpace(pedido.Lista))
        {
            if (!Enum.TryParse<ListaPrecio>(pedido.Lista, ignoreCase: false, out var l) || !Enum.IsDefined(l))
            {
                return Invalido("lista", "La lista tiene que ser Publico, Mecanicos o Mayorista.");
            }

            lista = l;
        }

        if (!Enum.TryParse<CondicionVenta>(pedido.CondicionVenta, ignoreCase: false, out var condicion) || !Enum.IsDefined(condicion))
        {
            return Invalido("condicionVenta", "La condición de venta tiene que ser Contado o CuentaCorriente.");
        }

        if (!cliente.Facturable && (tipo == TipoComprobante.Factura || tipo.EsPendienteDeFacturar()))
        {
            return Invalido("clienteId", $"{cliente.RazonSocial} está marcado como no facturable en su ficha.");
        }

        if (tipo == TipoComprobante.NotaPedido && (cliente.CondicionIva == CondicionIva.ConsumidorFinal || !cliente.CuentaCorriente))
        {
            return Invalido("clienteId", "La nota de pedido se hace solo a clientes con cuenta corriente.");
        }

        if (!Enum.TryParse<Moneda>(pedido.Moneda, ignoreCase: false, out var moneda) || !Enum.IsDefined(moneda))
        {
            return Invalido("moneda", "La moneda tiene que ser Pesos o Dolares.");
        }

        if (moneda == Moneda.Dolares && pedido.Cotizacion is not > 0)
        {
            return Invalido("cotizacion", "En dólares hace falta la cotización.");
        }

        if (tipo.EsPendienteDeFacturar())
        {
            condicion = CondicionVenta.Contado; // no se cobran: la condición la define la factura
        }
        else if (condicion == CondicionVenta.CuentaCorriente)
        {
            if (cliente.CondicionIva == CondicionIva.ConsumidorFinal || !cliente.CuentaCorriente)
            {
                return Invalido("condicionVenta", "El cliente no tiene cuenta corriente: la factura va de contado.");
            }

            if (pedido.Pagos is { Count: > 0 })
            {
                return Invalido("pagos", "En cuenta corriente no se cargan medios de pago: el total va a la cuenta del cliente.");
            }
        }

        if (pedido.Flete is < 0 or > 1_000_000_000)
        {
            return Invalido("flete", "El flete no puede ser negativo.");
        }

        if (pedido.Flete != 0 && tipo is TipoComprobante.NotaCredito)
        {
            return Invalido("flete", "La nota de crédito no lleva flete.");
        }

        var fecha = pedido.Fecha ?? DateOnly.FromDateTime(reloj.GetLocalNow().DateTime);
        if (pedido.FechaVencimiento is { } vence && vence < fecha)
        {
            return Invalido("fechaVencimiento", "El vencimiento no puede ser anterior a la fecha del comprobante.");
        }

        if (pedido.FechaEntrega is { } entrega && entrega < fecha)
        {
            return Invalido("fechaEntrega", "La fecha de entrega no puede ser anterior a la del comprobante.");
        }

        if (pedido.Prioridad is < 1 or > 9)
        {
            return Invalido("prioridad", "La prioridad va de 1 (urgente) a 9.");
        }

        if (new[] { pedido.ClaseComprobante, pedido.CuentaContable, pedido.Transporte }.Any(t => t?.Trim().Length > 100))
        {
            return Invalido("claseComprobante", "La clase, la cuenta y el transporte admiten hasta 100 letras.");
        }

        var otrasCuentas = (pedido.OtrasCuentas ?? []).Where(o => o.Importe != 0).ToList();
        if (otrasCuentas.Count > 20 || otrasCuentas.Any(o => string.IsNullOrWhiteSpace(o.Cuenta) || o.Cuenta.Trim().Length > 100
            || Math.Abs(o.Importe) > 1_000_000_000 || Math.Sign(o.Importe) != tipo.Signo()))
        {
            return Invalido("otrasCuentas", tipo.Signo() < 0
                ? "En otras cuentas, elegí la cuenta y cargá el importe en negativo (es una devolución)."
                : "En otras cuentas, elegí la cuenta y cargá un importe mayor a cero.");
        }

        var camposDinamicos = (pedido.CamposDinamicos ?? []).Where(c => !string.IsNullOrWhiteSpace(c.Valor)).ToList();
        if (camposDinamicos.Count > 30 || camposDinamicos.Any(c => string.IsNullOrWhiteSpace(c.Nombre) || c.Nombre.Trim().Length > 100 || c.Valor.Trim().Length > 500))
        {
            return Invalido("camposDinamicos", "Un campo dinámico lleva nombre y un valor de hasta 500 letras.");
        }

        if (pedido.Bultos is < 0 or > 9999)
        {
            return Invalido("bultos", "La cantidad de bultos tiene que estar entre 0 y 9999.");
        }

        if (pedido.GeneraRemito && tipo != TipoComprobante.Factura)
        {
            return Invalido("generaRemito", "Solo la factura genera remito.");
        }

        // La nota va con la letra de la factura que corrige, aunque el cliente haya cambiado después su condición de IVA.
        var original = asociado is { Tipo: TipoComprobante.Factura } ? asociado : null;
        var letra = original?.Letra ?? TipoComprobanteExtensiones.Letra(cliente.CondicionIva);
        var conIva = CalculadoraComprobante.PreciosConIva(circuito.Value, letra);
        var signo = tipo.Signo();
        var tabla = await precios.ObtenerAsync(ct);

        // Renglones: precio de lista del cliente y control de cantidades y descuentos.
        var idsArticulos = pedido.Items.Where(i => i.ArticuloId is not null).Select(i => i.ArticuloId!.Value).Distinct().ToList();
        var articulos = await contexto.Articulos.AsNoTracking().Where(a => idsArticulos.Contains(a.Id)).ToDictionaryAsync(a => a.Id, ct);
        // Vendedor: el elegido; si no, el del cliente; si no, el que factura.
        var vendedor = !string.IsNullOrWhiteSpace(pedido.Vendedor) ? pedido.Vendedor.Trim().ToLowerInvariant()
            : cliente.Vendedor ?? usuarioActual.Nombre;
        if (vendedor != usuarioActual.Nombre && !await contexto.Users.AnyAsync(u => u.UserName == vendedor && u.EsVendedor && u.Activo, ct))
        {
            return Invalido("vendedor", "El vendedor no existe o no está marcado como vendedor.");
        }

        var topeUsuario = await contexto.Users.Where(u => u.UserName == usuarioActual.Nombre).Select(u => u.TopeDescuento).FirstOrDefaultAsync(ct);

        var renglones = new List<(NuevoItemDto Item, Articulo? Articulo, RenglonACalcular Calculo, decimal PrecioListaNeto, string Descripcion)>();
        if (tipo != TipoComprobante.Factura && pedido.Items.Any(i => i.ItemOrigenId is not null))
        {
            return Invalido("items", "Solo la factura trae renglones de una nota de pedido o de un remito.");
        }

        for (var n = 0; n < pedido.Items.Count; n++)
        {
            var item = pedido.Items[n];
            var campo = $"items[{n}]";
            if (item.Cantidad == 0 || Math.Sign(item.Cantidad) != signo)
            {
                return Invalido(campo, signo < 0
                    ? "En una nota de crédito las cantidades van en negativo."
                    : "La cantidad tiene que ser mayor a cero.");
            }

            if (decimal.Round(item.Cantidad, 3) != item.Cantidad || Math.Abs(item.Cantidad) > 1_000_000)
            {
                return Invalido(campo, "La cantidad admite hasta 3 decimales.");
            }

            if (item.Bonificacion is < 0 or > 100)
            {
                return Invalido(campo, "La bonificación tiene que estar entre 0 % y 100 %.");
            }

            if (item.PrecioUnitario is < 0 or > 1_000_000_000)
            {
                return Invalido(campo, "El precio no puede ser negativo.");
            }

            Articulo? articulo = null;
            decimal precioListaNeto = 0;
            var alicuota = AlicuotaIva.General;
            string descripcion;
            if (item.ArticuloId is { } idArticulo)
            {
                // Lo que ya estaba en una nota de pedido o un remito se factura aunque después haya quedado inactivo.
                if (!articulos.TryGetValue(idArticulo, out articulo) || (!articulo.Activo && item.ItemOrigenId is null))
                {
                    return Invalido(campo, "El artículo no existe o está dado de baja.");
                }

                alicuota = articulo.AlicuotaIva;
                precioListaNeto = PrecioNetoCliente(tabla, articulo, cliente, lista);
                descripcion = string.IsNullOrWhiteSpace(item.Descripcion) ? articulo.Descripcion : item.Descripcion.Trim();
            }
            else
            {
                if (tipo != TipoComprobante.NotaDebito || string.IsNullOrWhiteSpace(item.Descripcion) || item.PrecioUnitario is null)
                {
                    return Invalido(campo, "Elegí un artículo. Solo las notas de débito admiten conceptos libres, con descripción y precio.");
                }

                descripcion = item.Descripcion.Trim();
            }

            if (descripcion.Length > 300)
            {
                return Invalido(campo, "La descripción admite hasta 300 caracteres.");
            }

            var tasa = alicuota.Porcentaje() / 100m;
            var precioMostrado = item.PrecioUnitario
                ?? (conIva ? CalculadoraComprobante.Redondear(precioListaNeto * (1 + tasa)) : precioListaNeto);
            renglones.Add((item, articulo, new RenglonACalcular(item.Cantidad, precioMostrado, item.Bonificacion, alicuota, articulo?.ImpuestoInterno ?? 0), precioListaNeto, descripcion));
        }

        var flete = CalculadoraComprobante.Redondear(pedido.Flete);
        var descuentoImporte = CalculadoraComprobante.Redondear(pedido.DescuentoImporte);
        var totales = CalculadoraComprobante.Calcular(conIva, renglones.Select(r => r.Calculo).ToList(), pedido.DescuentoPorcentaje,
            flete + otrasCuentas.Sum(o => CalculadoraComprobante.Redondear(o.Importe)), descuentoImporte);
        if (descuentoImporte > Math.Abs(totales.Subtotal))
        {
            return Invalido("descuentoImporte", $"El descuento no puede superar el subtotal ({Pesos(Math.Abs(totales.Subtotal))}).");
        }

        var descuento = descuentoImporte > 0 ? CalculadoraComprobante.PorcentajeDe(descuentoImporte, totales.Subtotal) : pedido.DescuentoPorcentaje;

        // Tope de descuento: el menor entre el del usuario y el del artículo para la lista del cliente.
        if (tipo is TipoComprobante.Factura or TipoComprobante.NotaPedido or TipoComprobante.Remito)
        {
            for (var n = 0; n < renglones.Count; n++)
            {
                var (_, articulo, calculo, listaNeto, _) = renglones[n];
                if (articulo is null)
                {
                    continue;
                }

                var tope = Minimo(articulo.DescuentoMaximo(lista ?? cliente.Lista), topeUsuario);
                var efectivo = CalculadoraComprobante.DescuentoEfectivo(listaNeto, totales.Renglones[n].PrecioUnitarioNeto, calculo.Bonificacion, descuento);
                if (tope is { } t && efectivo > t + 0.01m)
                {
                    return Invalido($"items[{n}]",
                        $"{articulo.Codigo}: el descuento queda en {efectivo.ToString("0.##", Cultura)} % y el máximo permitido es {t.ToString("0.##", Cultura)} %.");
                }
            }
        }

        // Cobro: la suma de los medios tiene que dar el total.
        var pagos = new List<PagoComprobante>();
        for (var n = 0; n < (pedido.Pagos?.Count ?? 0); n++)
        {
            var (pago, error) = LectorPagos.Leer<PagoComprobante>(pedido.Pagos![n], signo, retenciones: signo > 0, saldoAFavor: tipo == TipoComprobante.Factura);
            if (error is not null)
            {
                return Invalido($"pagos[{n}]", error);
            }

            pagos.Add(pago!);
        }

        await contexto.AsignarCuentasAsync(pagos, ct);

        if (condicion == CondicionVenta.CuentaCorriente)
        {
            pagos.Add(new PagoComprobante { Medio = MedioPago.CuentaCorriente, Importe = totales.Total });
        }

        var cargado = pagos.Sum(p => p.Importe);
        if (tipo.EsPendienteDeFacturar())
        {
            if (pagos.Count > 0)
            {
                return Invalido("pagos", "La nota de pedido y el remito no se cobran: se cobra la factura.");
            }
        }
        else if (Math.Abs(cargado - totales.Total) > Tolerancia)
        {
            return Invalido("pagos",
                $"Lo cargado ({Pesos(cargado)}) no coincide con el total ({Pesos(totales.Total)}). Diferencia: {Pesos(totales.Total - cargado)}.");
        }

        var cuentaCorriente = pagos.Where(p => p.Medio == MedioPago.CuentaCorriente).Sum(p => p.Importe);
        var aFavor = pagos.Where(p => p.Medio == MedioPago.SaldoAFavor).Sum(p => p.Importe);
        if (cuentaCorriente > 0)
        {
            if (!cliente.CuentaCorriente)
            {
                return Invalido("pagos", "El cliente no tiene cuenta corriente: cobrale con otro medio.");
            }

            if (tipo == TipoComprobante.Factura && await contexto.BloqueoCuentaAsync(cliente, modoActual.Modo, Hoy, ct) is { } bloqueo)
            {
                return Invalido("condicionVenta", bloqueo);
            }
        }

        // La nota de pedido y el remito todavía no son deuda, pero se controlan igual: si no, el problema recién salta al facturar.
        var aCuenta = tipo.EsPendienteDeFacturar() ? totales.Total : cuentaCorriente;
        if (pedido.ValidaCuentaCorriente && aCuenta > 0)
        {
            if (tipo.EsPendienteDeFacturar() && await contexto.BloqueoCuentaAsync(cliente, modoActual.Modo, Hoy, ct) is { } frenada)
            {
                return Invalido("validaCuentaCorriente", $"{frenada} Para hacerlo igual, destildá \"Valida cuenta corriente\".");
            }

            // Si la factura solo trae pedidos ya aceptados no suma nada nuevo: los otros pendientes no la frenan.
            var seFactura = pedido.Items.Where(i => i.ItemOrigenId is not null)
                .GroupBy(i => i.ItemOrigenId!.Value).ToDictionary(g => g.Key, g => g.Sum(i => i.Cantidad));
            var sinFacturar = pedido.Items.All(i => i.ItemOrigenId is not null) ? 0
                : await contexto.SinFacturarAsync(cliente.Id, modoActual.Modo, ct, seFactura: seFactura);
            if (await ExcesoDeCreditoAsync(cliente, aCuenta, sinFacturar, fecha, ct) is { } exceso)
            {
                return Invalido("validaCuentaCorriente", exceso);
            }
        }

        var comprobante = new Comprobante
        {
            Circuito = circuito.Value,
            Tipo = tipo,
            Letra = letra,
            PuntoVenta = await contexto.PuntoVentaAsync(opciones, circuito.Value, ct),
            Fecha = fecha,
            FechaVencimiento = pedido.FechaVencimiento ?? (cuentaCorriente > 0 ? fecha.AddDays(opciones.DiasVencimiento) : null),
            CondicionVenta = condicion,
            Flete = flete,
            Bultos = pedido.Bultos is > 0 ? pedido.Bultos : null,
            ValidaCuentaCorriente = pedido.ValidaCuentaCorriente,
            Moneda = moneda,
            Cotizacion = moneda == Moneda.Dolares ? pedido.Cotizacion : null,
            RegistradoEn = reloj.GetUtcNow(),
            Usuario = usuarioActual.Nombre,
            Vendedor = vendedor.Length > 100 ? vendedor[..100] : vendedor,
            ClienteId = cliente.Id,
            ClienteCodigo = cliente.Codigo,
            RazonSocial = cliente.RazonSocial,
            Cuit = original is null ? cliente.Cuit : original.Cuit,
            CondicionIva = original?.CondicionIva ?? cliente.CondicionIva,
            Direccion = cliente.Direccion,
            Lista = lista ?? cliente.Lista,
            DepositoId = depositoId.Value,
            DescuentoPorcentaje = descuento,
            DescuentoImporte = descuentoImporte,
            Neto = totales.Neto,
            Iva21 = totales.Iva21,
            Iva105 = totales.Iva105,
            Exento = totales.Exento,
            Total = totales.Total,
            ImporteCuentaCorriente = cuentaCorriente + aFavor, // lo pagado con saldo a favor entra a la cuenta y sale con su recibo
            ComprobanteAsociadoId = asociado?.Id,
            Observaciones = string.IsNullOrWhiteSpace(pedido.Observaciones) ? null : pedido.Observaciones.Trim(),
            ClaseComprobante = Limpio(pedido.ClaseComprobante),
            CuentaContable = Limpio(pedido.CuentaContable),
            Transporte = Limpio(pedido.Transporte),
            ImpuestosInternos = totales.ImpuestosInternos,
            OtrasCuentas = otrasCuentas.Select(o => new OtraCuenta { Cuenta = o.Cuenta.Trim(), Importe = CalculadoraComprobante.Redondear(o.Importe) }).ToList(),
            CamposDinamicos = camposDinamicos.Select(c => new CampoDinamico { Nombre = c.Nombre.Trim(), Valor = c.Valor.Trim() }).ToList(),
            FechaEntrega = tipo == TipoComprobante.NotaPedido ? pedido.FechaEntrega : null,
            Prioridad = tipo == TipoComprobante.NotaPedido ? pedido.Prioridad : null,
            Pagos = pagos,
        };
        for (var n = 0; n < renglones.Count; n++)
        {
            var (_, articulo, calculo, listaNeto, descripcion) = renglones[n];
            comprobante.Items.Add(new ItemComprobante
            {
                Linea = n + 1,
                ArticuloId = articulo?.Id,
                Codigo = articulo?.Codigo,
                Descripcion = descripcion,
                Cantidad = calculo.Cantidad,
                PrecioUnitarioNeto = totales.Renglones[n].PrecioUnitarioNeto,
                PrecioListaNeto = listaNeto,
                Bonificacion = calculo.Bonificacion,
                AlicuotaIva = calculo.AlicuotaIva,
                TotalNeto = totales.Renglones[n].TotalNeto,
                ImpuestoInterno = calculo.ImpuestoInterno,
                GarantiaMeses = articulo?.GarantiaMeses,
                ItemOrigenId = renglones[n].Item.ItemOrigenId,
                CantidadConfirmada = tipo == TipoComprobante.NotaPedido ? 0 : calculo.Cantidad,
            });
        }

        if (comprobante.Observaciones?.Length > 1000)
        {
            return Invalido("observaciones", "Las observaciones admiten hasta 1000 caracteres.");
        }

        // Los que quedaron esperando van primero: ARCA autoriza en orden. Aparte, para no perder su CAE si este se rechaza.
        var pideCae = !tipo.EsPendienteDeFacturar() && circuito == Circuito.Blanco && await arca.PideCaeAsync(ct);
        if (pideCae)
        {
            if (asociado is { CaePendiente: true })
            {
                return Invalido("comprobanteAsociadoId", $"{asociado.NumeroCompleto} todavía espera el CAE de ARCA: primero tiene que autorizarse.");
            }

            await arca.PedirPendientesAsync(TimeSpan.FromSeconds(4), ct);
        }

        await using var transaccion = await contexto.Database.BeginTransactionAsync(ct);
        if (await MarcarFacturadoAsync(comprobante, ct) is { } errorOrigen)
        {
            return Invalido("items", errorOrigen);
        }

        comprobante.Numero = await ProximoNumeroAsync(comprobante, ct);

        // Stock: la factura y el presupuesto descuentan (también lo que viene de un remito); la nota de crédito devuelve.
        // La nota de débito, la nota de pedido y el remito no mueven stock.
        if (tipo is TipoComprobante.Factura or TipoComprobante.NotaCredito)
        {
            var porArticulo = comprobante.Items.Where(i => i.ArticuloId is not null)
                .GroupBy(i => i.ArticuloId!.Value)
                .Select(g => (Id: g.Key, Cantidad: g.Sum(i => i.Cantidad)))
                .OrderBy(x => x.Id); // siempre en el mismo orden, para no trabarse con otra venta simultánea
            foreach (var (id, cantidad) in porArticulo)
            {
                var error = await MoverStockAsync(articulos[id], comprobante, -cantidad, tabla, ct);
                if (error is not null)
                {
                    return Invalido("items", error);
                }
            }
        }

        contexto.Comprobantes.Add(comprobante);
        if (aFavor > 0 && await UsarSaldoAFavorAsync(comprobante, aFavor, ct) is { } sinSaldo)
        {
            return Invalido("pagos", sinSaldo);
        }

        // "Genera remito": el remito que acompaña la mercadería, ya facturado (no queda pendiente ni mueve stock).
        Comprobante? remito = null;
        if (pedido.GeneraRemito)
        {
            remito = new Comprobante
            {
                Circuito = comprobante.Circuito, Tipo = TipoComprobante.Remito, Letra = comprobante.Letra, PuntoVenta = comprobante.PuntoVenta,
                Fecha = comprobante.Fecha, RegistradoEn = comprobante.RegistradoEn, Usuario = comprobante.Usuario, Vendedor = comprobante.Vendedor,
                ClienteId = comprobante.ClienteId, ClienteCodigo = comprobante.ClienteCodigo, RazonSocial = comprobante.RazonSocial,
                Cuit = comprobante.Cuit, CondicionIva = comprobante.CondicionIva, Direccion = comprobante.Direccion, Lista = comprobante.Lista,
                DepositoId = comprobante.DepositoId, DescuentoPorcentaje = comprobante.DescuentoPorcentaje,
                DescuentoImporte = comprobante.DescuentoImporte, Neto = comprobante.Neto,
                Iva21 = comprobante.Iva21, Iva105 = comprobante.Iva105, Exento = comprobante.Exento, Total = comprobante.Total,
                Flete = comprobante.Flete, Bultos = comprobante.Bultos,
                ValidaCuentaCorriente = comprobante.ValidaCuentaCorriente, ComprobanteAsociadoId = comprobante.Id,
                Observaciones = comprobante.Observaciones, ClaseComprobante = comprobante.ClaseComprobante,
                CuentaContable = comprobante.CuentaContable, Transporte = comprobante.Transporte,
                ImpuestosInternos = comprobante.ImpuestosInternos,
                OtrasCuentas = comprobante.OtrasCuentas.Select(o => new OtraCuenta { Cuenta = o.Cuenta, Importe = o.Importe }).ToList(),
                CamposDinamicos = comprobante.CamposDinamicos.Select(c => new CampoDinamico { Nombre = c.Nombre, Valor = c.Valor }).ToList(),
                Items = comprobante.Items.Select(i => new ItemComprobante
                {
                    Linea = i.Linea, ArticuloId = i.ArticuloId, Codigo = i.Codigo, Descripcion = i.Descripcion, Cantidad = i.Cantidad,
                    PrecioUnitarioNeto = i.PrecioUnitarioNeto, PrecioListaNeto = i.PrecioListaNeto, Bonificacion = i.Bonificacion,
                    AlicuotaIva = i.AlicuotaIva, TotalNeto = i.TotalNeto, ImpuestoInterno = i.ImpuestoInterno, GarantiaMeses = i.GarantiaMeses, CantidadFacturada = i.Cantidad, CantidadConfirmada = i.Cantidad,
                }).ToList(),
            };
            remito.Numero = await ProximoNumeroAsync(remito, ct);
            contexto.Comprobantes.Add(remito);
        }

        // Los cheques recibidos quedan en cartera.
        foreach (var (pago, dato) in pagos.Zip(pedido.Pagos ?? []))
        {
            if (pago is { Medio: MedioPago.Cheque, Importe: > 0 })
            {
                var cheque = LectorPagos.Cheque(pago, dato.Cheque, cliente, circuito.Value, fecha);
                cheque.ComprobanteId = comprobante.Id;
                await contexto.NumerarAsync(cheque, ct);
                contexto.Cheques.Add(cheque);
            }
        }

        await contexto.SaveChangesAsync(ct);

        // Lo último, con todo ya controlado: si ARCA lo rechaza no se graba nada, y el número queda libre.
        if (pideCae)
        {
            if (await arca.AutorizarAsync(comprobante, ct) is { } rechazo)
            {
                return Invalido("arca", $"ARCA no autorizó el comprobante, así que no se grabó. {rechazo}");
            }

            // Ya autorizado hay que guardarlo sí o sí, aunque el programa cliente haya cortado.
            await contexto.SaveChangesAsync(CancellationToken.None);
            await transaccion.CommitAsync(CancellationToken.None);
        }
        else
        {
            await transaccion.CommitAsync(ct);
        }

        contexto.ChangeTracker.Clear();
        return Resultado<ComprobanteDto>.Ok(ADto(comprobante, totales.Subtotal) with { RemitoId = remito?.Id });
    }

    public async Task<ComprobanteDto?> ObtenerAsync(Guid id, CancellationToken ct = default)
    {
        var c = await Visibles().AsNoTracking().Include(x => x.Items).Include(x => x.Pagos).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (c is null)
        {
            return null;
        }

        c.Items = c.Items.OrderBy(i => i.Linea).ToList();
        var subtotal = CalculadoraComprobante.Calcular(
            CalculadoraComprobante.PreciosConIva(c.Circuito, c.Letra),
            c.Items.Select(i => new RenglonACalcular(i.Cantidad, PrecioMostrado(c, i), i.Bonificacion, i.AlicuotaIva)).ToList(),
            c.DescuentoPorcentaje).Subtotal;
        return ADto(c, subtotal);
    }

    public async Task<PaginaDto<ComprobanteResumenDto>> BuscarAsync(FiltroComprobantesDto filtro, CancellationToken ct = default)
    {
        var consulta = Visibles().AsNoTracking();
        if (filtro.Desde is { } desde)
        {
            consulta = consulta.Where(c => c.Fecha >= desde);
        }

        if (filtro.Hasta is { } hasta)
        {
            consulta = consulta.Where(c => c.Fecha <= hasta);
        }

        if (filtro.ClienteId is { } cliente)
        {
            consulta = consulta.Where(c => c.ClienteId == cliente);
        }

        if (Enum.TryParse<TipoComprobante>(filtro.Tipo, out var tipo))
        {
            consulta = consulta.Where(c => c.Tipo == tipo);
        }

        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            var texto = filtro.Texto.Trim();
            var clientes = await contexto.Clientes.IdsPorTextoAsync(texto, ct);
            var numero = long.TryParse(texto, out var n) ? n : -1;
            consulta = consulta.Where(c => clientes.Contains(c.ClienteId) || c.Numero == numero);
        }

        if (filtro.SinFacturar)
        {
            consulta = consulta.Where(c => (c.Tipo == TipoComprobante.NotaPedido || c.Tipo == TipoComprobante.Remito) && !c.Anulado
                && c.Items.Any(i => i.CantidadFacturada < i.Cantidad));
        }

        var pagina = Math.Max(1, filtro.Pagina);
        var tamano = Math.Clamp(filtro.TamanoPagina, 1, 200);
        var total = await consulta.CountAsync(ct);
        var filas = await consulta.OrderByDescending(c => c.Fecha).ThenByDescending(c => c.RegistradoEn)
            .Skip((pagina - 1) * tamano).Take(tamano)
            .Select(c => new { Comprobante = c, Falta = c.Items.Any(i => i.CantidadFacturada < i.Cantidad) }).ToListAsync(ct);
        return new PaginaDto<ComprobanteResumenDto>(
            filas.Select(f => (c: f.Comprobante, f.Falta)).Select(x => new ComprobanteResumenDto(x.c.Id, x.c.Tipo.Nombre(x.c.Circuito), x.c.NumeroCompleto,
                x.c.Fecha, x.c.ClienteCodigo, x.c.RazonSocial, x.c.Total, x.c.Vendedor, x.c.Tipo.ToString(), x.c.CondicionVenta.ToString(), x.c.Anulado,
                x.c.Tipo.EsPendienteDeFacturar() && !x.c.Anulado && x.Falta, x.c.CaePendiente)).ToList(),
            total, pagina, tamano);
    }

    /// <summary>Lo que se puede ver según el modo: blanco y negro, cada uno lo suyo; gris, los dos.</summary>
    private IQueryable<Comprobante> Visibles() => contexto.Comprobantes.Visibles(modoActual.Modo);

    /// <summary>
    /// Renglones de la factura que vienen de una nota de pedido o un remito: suma lo facturado en el original.
    /// Las filas quedan bloqueadas hasta el final, así dos facturas no facturan dos veces lo mismo.
    /// </summary>
    private async Task<string?> MarcarFacturadoAsync(Comprobante factura, CancellationToken ct)
    {
        var porOrigen = factura.Items.Where(i => i.ItemOrigenId is not null)
            .GroupBy(i => i.ItemOrigenId!.Value)
            .ToDictionary(g => g.Key, g => (Cantidad: g.Sum(i => i.Cantidad), ArticuloId: g.First().ArticuloId));
        if (porOrigen.Count == 0)
        {
            return null;
        }

        var ids = porOrigen.Keys.OrderBy(id => id).ToArray();
        var originales = await contexto.Set<ItemComprobante>()
            .FromSqlInterpolated($"SELECT * FROM items_comprobante WHERE id = ANY({ids}) ORDER BY id FOR UPDATE")
            .ToListAsync(ct);
        var idsComprobantes = originales.Select(i => i.ComprobanteId).Distinct().ToList();
        var cabeceras = await contexto.Comprobantes.AsNoTracking().Where(c => idsComprobantes.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
        foreach (var (id, (cantidad, articuloId)) in porOrigen)
        {
            var original = originales.FirstOrDefault(i => i.Id == id);
            if (original is null || !cabeceras.TryGetValue(original.ComprobanteId, out var cabecera)
                || !cabecera.Tipo.EsPendienteDeFacturar() || cabecera.Circuito != factura.Circuito || cabecera.ClienteId != factura.ClienteId)
            {
                return "Un renglón viene de una nota de pedido o un remito que no existe o es de otro cliente.";
            }

            var origen = $"{cabecera.Tipo.Nombre(cabecera.Circuito)} {cabecera.NumeroCompleto}";
            if (cabecera.Anulado)
            {
                return $"{origen} está anulado.";
            }

            if (original.ArticuloId != articuloId)
            {
                return $"Un renglón no coincide con el artículo de {origen}.";
            }

            if (cantidad > original.Pendiente)
            {
                return $"{original.Codigo} {original.Descripcion}: de {origen} hay {original.Pendiente.ToString("0.###", Cultura)} confirmado sin facturar.";
            }

            original.CantidadFacturada += cantidad;
        }

        return null;
    }

    /// <summary>Lo que debe el cliente en la cuenta corriente del circuito actual (en gris, de los dos).</summary>
    public async Task<SaldoClienteDto> SaldoCuentaCorrienteAsync(Guid clienteId, CancellationToken ct = default)
    {
        var (saldo, cheques) = await contexto.SaldoClienteAsync(clienteId, modoActual.Modo, Hoy, ct);
        var aFavor = (await contexto.PartidasClientesAsync([clienteId], modoActual.Modo, ct)).Where(p => p.Deuda < 0).Sum(p => -p.Deuda);
        return new SaldoClienteDto(saldo, cheques, await contexto.SinFacturarAsync(clienteId, modoActual.Modo, ct), aFavor);
    }

    /// <summary>
    /// Paga parte de la factura con los créditos del cliente, del más viejo al más nuevo. Deja un recibo sin plata que une los
    /// créditos con la factura: así la cuenta cierra y se ve de dónde salió.
    /// </summary>
    /// <returns>El error, o null si alcanzó.</returns>
    private async Task<string?> UsarSaldoAFavorAsync(Comprobante factura, decimal importe, CancellationToken ct)
    {
        // El cliente queda bloqueado hasta el final: el mismo crédito no se usa dos veces.
        await contexto.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM clientes WHERE id = {factura.ClienteId} FOR UPDATE", ct);
        var creditos = (await contexto.PartidasClientesAsync([factura.ClienteId], modoActual.Modo, ct)).Where(p => p.Deuda < 0).OrderBy(p => p.Fecha).ToList();
        var disponible = -creditos.Sum(p => p.Deuda);
        if (importe > disponible)
        {
            return $"El cliente tiene {Pesos(disponible)} a favor y se quieren usar {Pesos(importe)}.";
        }

        var recibo = new Recibo
        {
            Circuito = factura.Circuito,
            PuntoVenta = factura.PuntoVenta,
            Fecha = factura.Fecha,
            RegistradoEn = factura.RegistradoEn,
            Usuario = factura.Usuario,
            ClienteId = factura.ClienteId,
            ClienteCodigo = factura.ClienteCodigo,
            RazonSocial = factura.RazonSocial,
            Cuit = factura.Cuit,
            Observaciones = $"Saldo a favor usado en {factura.NumeroCompleto}",
            Aplicaciones = [new AplicacionRecibo { ComprobanteId = factura.Id, Importe = importe }],
        };
        var falta = importe;
        foreach (var credito in creditos.TakeWhile(_ => falta > 0))
        {
            var usa = Math.Min(falta, -credito.Deuda);
            falta -= usa;
            recibo.Aplicaciones.Add(new AplicacionRecibo
            {
                ComprobanteId = credito.Origen == Partida.DeComprobante ? credito.Id : null,
                ReciboOrigenId = credito.Origen == Partida.DeRecibo ? credito.Id : null,
                SaldoInicialId = credito.Origen == Partida.DeSaldoInicial ? credito.Id : null,
                Importe = -usa,
            });
        }

        recibo.Numero = await contexto.TomarNumeroAsync(recibo.Circuito, Numeracion.Recibo, "X", recibo.PuntoVenta, ct);
        contexto.Recibos.Add(recibo);
        return null;
    }

    private DateOnly Hoy => DateOnly.FromDateTime(reloj.GetLocalNow().DateTime);

    /// <summary>Notas de pedido y remitos del cliente con algo sin facturar, más viejos primero.</summary>
    public async Task<Resultado<IReadOnlyList<PendienteFacturarDto>>> PendientesAsync(Guid clienteId, CancellationToken ct = default)
    {
        var cliente = await contexto.Clientes.AsNoTracking().FirstOrDefaultAsync(c => c.Id == clienteId, ct);
        if (cliente is null)
        {
            return Resultado<IReadOnlyList<PendienteFacturarDto>>.Invalido("clienteId", "Elegí el cliente primero.");
        }

        var circuito = modoActual.Modo == ModoTrabajo.Negro ? Circuito.Negro : Circuito.Blanco;
        var comprobantes = await contexto.Comprobantes.AsNoTracking().Include(c => c.Items)
            .Where(c => c.ClienteId == clienteId && c.Circuito == circuito && !c.Anulado
                && (c.Tipo == TipoComprobante.NotaPedido || c.Tipo == TipoComprobante.Remito)
                && c.Items.Any(i => i.CantidadFacturada < i.CantidadConfirmada))
            .OrderBy(c => c.Fecha).ThenBy(c => c.Numero)
            .Take(MaximoResultados)
            .ToListAsync(ct);
        var idsArticulos = comprobantes.SelectMany(c => c.Items).Where(i => i.ArticuloId is not null).Select(i => i.ArticuloId!.Value).Distinct().ToList();
        var articulos = await contexto.Articulos.AsNoTracking().Include(a => a.Marca).Include(a => a.Rubro).Include(a => a.Familia)
            .Where(a => idsArticulos.Contains(a.Id)).ToListAsync(ct);
        var porId = (await ADtoVentaAsync(articulos, cliente, null, ct)).ToDictionary(a => a.Id);
        var codigosOrigen = (await contexto.ProveedoresDeAsync(idsArticulos, ct)).ToDictionary(g => g.Key,
            g => (IReadOnlyList<string>)g.Select(p => p.CodigoArticulo?.Trim() ?? "").Where(c => c.Length > 0).ToList());

        // Como los va a mostrar la factura: la condición de IVA del cliente pudo cambiar desde el pedido.
        var conIva = CalculadoraComprobante.PreciosConIva(circuito, TipoComprobanteExtensiones.Letra(cliente.CondicionIva));
        return Resultado<IReadOnlyList<PendienteFacturarDto>>.Ok(comprobantes.Select(c => new PendienteFacturarDto(
                c.Id, c.Tipo.Nombre(c.Circuito), c.NumeroCompleto, c.Fecha, c.Total,
                c.Items.Where(i => i.Pendiente > 0 && i.ArticuloId is not null && porId.ContainsKey(i.ArticuloId.Value))
                    .OrderBy(i => i.Linea)
                    .Select(i => new ItemPendienteDto(i.Id, i.Pendiente, PrecioMostrado(conIva, i), i.Bonificacion, porId[i.ArticuloId!.Value], i.Linea,
                        codigosOrigen.GetValueOrDefault(i.ArticuloId.Value)))
                    .ToList(),
                c.DescuentoPorcentaje, c.ValidaCuentaCorriente, c.Tipo == TipoComprobante.Remito, c.Transporte))
            .ToList());
    }

    /// <summary>
    /// Planilla de notas de pedido: las más nuevas primero, con lo pedido, lo confirmado y lo facturado, y al pie el
    /// sumario por estado de todo lo filtrado.
    /// </summary>
    public async Task<PlanillaPedidosDto> NotasPedidoAsync(FiltroNotasPedidoDto filtro, CancellationToken ct = default)
    {
        var consulta = Visibles().AsNoTracking().Where(c => c.Tipo == TipoComprobante.NotaPedido);
        if (filtro.Desde is { } desde)
        {
            consulta = filtro.PorEntrega ? consulta.Where(c => c.FechaEntrega >= desde) : consulta.Where(c => c.Fecha >= desde);
        }

        if (filtro.Hasta is { } hasta)
        {
            consulta = filtro.PorEntrega ? consulta.Where(c => c.FechaEntrega <= hasta) : consulta.Where(c => c.Fecha <= hasta);
        }

        if (!string.IsNullOrWhiteSpace(filtro.Vendedor))
        {
            consulta = consulta.Where(c => c.Vendedor == filtro.Vendedor);
        }

        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            var texto = filtro.Texto.Trim();
            var clientes = await contexto.Clientes.IdsPorTextoAsync(texto, ct);
            var numero = long.TryParse(texto, out var n) ? n : -1;
            consulta = consulta.Where(c => clientes.Contains(c.ClienteId) || c.Numero == numero);
        }

        var conEstado = consulta.Select(c => new
        {
            Comprobante = c,
            Estado = c.Anulado ? EstadoPedido.Anulado
                : !c.Items.Any(i => i.CantidadFacturada < i.Cantidad) ? EstadoPedido.Finalizado
                : !c.Items.Any(i => i.CantidadConfirmada < i.Cantidad) ? EstadoPedido.Preparado
                : c.Items.Any(i => i.CantidadConfirmada > 0) ? EstadoPedido.EnProceso
                : EstadoPedido.SinEmpezar,
        }).Where(x => (filtro.SinEmpezar && x.Estado == EstadoPedido.SinEmpezar)
            || (filtro.EnProceso && x.Estado == EstadoPedido.EnProceso)
            || (filtro.Preparados && x.Estado == EstadoPedido.Preparado)
            || (filtro.Finalizados && x.Estado == EstadoPedido.Finalizado)
            || (filtro.Anulados && x.Estado == EstadoPedido.Anulado));

        var sumario = (await conEstado.Select(x => new { x.Estado, x.Comprobante.Total }).ToListAsync(ct))
            .GroupBy(x => x.Estado).OrderBy(g => g.Key)
            .Select(g => new TotalEstadoDto(g.Key.ToString(), g.Count(), g.Sum(x => x.Total)))
            .ToList();
        var pagina = Math.Max(1, filtro.Pagina);
        var tamano = Math.Clamp(filtro.TamanoPagina, 1, 200);
        var filas = await conEstado.Select(x => x.Comprobante).OrderByDescending(c => c.Fecha).ThenByDescending(c => c.Numero)
            .Skip((pagina - 1) * tamano).Take(tamano)
            .Select(c => new NotaPedidoResumenDto(c.Id, c.NumeroCompleto, c.Fecha, c.ClienteCodigo, c.RazonSocial, c.Vendedor, c.Total,
                c.Items.Sum(i => i.Cantidad), c.Items.Sum(i => i.CantidadConfirmada), c.Items.Sum(i => i.CantidadFacturada), c.Anulado,
                c.FechaEntrega, c.Prioridad, contexto.Clientes.Where(x => x.Id == c.ClienteId).Select(x => x.Telefono).FirstOrDefault()))
            .ToListAsync(ct);
        return new PlanillaPedidosDto(filas, sumario.Sum(s => s.Cantidad), pagina, tamano, sumario);
    }

    private enum EstadoPedido
    {
        SinEmpezar,
        EnProceso,
        Preparado,
        Finalizado,
        Anulado,
    }

    /// <summary>
    /// Planilla de notas de pedido: confirma lo que hay para entregar (Preparado) y corrige artículos y cantidades.
    /// Los renglones que no vienen se borran. Lo ya facturado de un renglón no se puede sacar.
    /// </summary>
    public async Task<Resultado<ComprobanteDto>> EditarNotaPedidoAsync(Guid id, EditarNotaPedidoDto datos, CancellationToken ct = default)
    {
        if (modoActual.Modo == ModoTrabajo.Gris)
        {
            return Invalido("modo", "En modo gris no se modifican comprobantes.");
        }

        var c = await Visibles().Include(x => x.Items).Include(x => x.Pagos).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (c is null)
        {
            return Resultado<ComprobanteDto>.NoEncontrado();
        }

        if (c.Tipo != TipoComprobante.NotaPedido)
        {
            return Invalido("id", "Solo se corrigen notas de pedido.");
        }

        if (c.Anulado)
        {
            return Invalido("id", "La nota de pedido está anulada.");
        }

        if (datos.Items is not { Count: > 0 })
        {
            return Invalido("items", "La nota de pedido tiene que tener al menos un renglón. Para dejarla sin efecto, anulala.");
        }

        var (totalAnterior, validabaAntes) = (c.Total, c.ValidaCuentaCorriente);
        if (datos.Cabecera is { } cabecera)
        {
            if (cabecera.FechaEntrega is { } entrega && entrega < c.Fecha)
            {
                return Invalido("fechaEntrega", "La fecha de entrega no puede ser anterior a la del comprobante.");
            }

            if (cabecera.Prioridad is < 1 or > 9)
            {
                return Invalido("prioridad", "La prioridad va de 1 (urgente) a 9.");
            }

            if (cabecera.Transporte?.Trim().Length > 100 || cabecera.Observaciones?.Trim().Length > 1000)
            {
                return Invalido("observaciones", "El transporte admite hasta 100 letras y los comentarios hasta 1000.");
            }

            c.FechaEntrega = cabecera.FechaEntrega;
            c.Prioridad = cabecera.Prioridad;
            c.Transporte = Limpio(cabecera.Transporte);
            c.Observaciones = Limpio(cabecera.Observaciones);
            c.ValidaCuentaCorriente = cabecera.ValidaCuentaCorriente ?? c.ValidaCuentaCorriente;
        }

        var cliente = await contexto.Clientes.AsNoTracking().FirstAsync(x => x.Id == c.ClienteId, ct);
        var tabla = await precios.ObtenerAsync(ct);
        var conIva = CalculadoraComprobante.PreciosConIva(c.Circuito, c.Letra);
        var idsArticulos = datos.Items.Where(i => i.ArticuloId is not null).Select(i => i.ArticuloId!.Value).Distinct().ToList();
        var articulos = await contexto.Articulos.AsNoTracking().Where(a => idsArticulos.Contains(a.Id)).ToDictionaryAsync(a => a.Id, ct);
        var existentes = c.Items.ToDictionary(i => i.Id);

        var quedan = new List<(ItemComprobante Item, RenglonACalcular Calculo)>();
        for (var n = 0; n < datos.Items.Count; n++)
        {
            var d = datos.Items[n];
            var campo = $"items[{n}]";
            if (d.Cantidad <= 0 || decimal.Round(d.Cantidad, 3) != d.Cantidad || d.Cantidad > 1_000_000)
            {
                return Invalido(campo, "La cantidad tiene que ser mayor a cero, con hasta 3 decimales.");
            }

            if (d.CantidadConfirmada < 0 || d.CantidadConfirmada > d.Cantidad || decimal.Round(d.CantidadConfirmada, 3) != d.CantidadConfirmada)
            {
                return Invalido(campo, "Lo preparado va de 0 a la cantidad pedida.");
            }

            if (d.Bonificacion is < 0 or > 100)
            {
                return Invalido(campo, "La bonificación tiene que estar entre 0 % y 100 %.");
            }

            if (d.PrecioUnitario is < 0 or > 1_000_000_000)
            {
                return Invalido(campo, "El precio no puede ser negativo.");
            }

            ItemComprobante item;
            Articulo? articulo = null;
            if (d.ArticuloId is { } idArticulo && (!articulos.TryGetValue(idArticulo, out articulo) || (!articulo.Activo && d.ItemId is null)))
            {
                return Invalido(campo, "El artículo no existe o está dado de baja.");
            }

            if (d.ItemId is { } itemId)
            {
                if (!existentes.Remove(itemId, out item!))
                {
                    return Invalido(campo, "El renglón no es de esta nota de pedido.");
                }

                if (articulo is not null && articulo.Id != item.ArticuloId)
                {
                    if (!articulo.Activo)
                    {
                        return Invalido(campo, "El artículo no existe o está dado de baja.");
                    }

                    if (item.CantidadFacturada > 0)
                    {
                        return Invalido(campo, $"{item.Codigo}: ya se facturó una parte, no se puede cambiar el artículo.");
                    }

                    CambiarArticulo(item, articulo, PrecioNetoCliente(tabla, articulo, cliente, c.Lista));
                }
            }
            else
            {
                if (articulo is null)
                {
                    return Invalido(campo, "Elegí el artículo del renglón nuevo.");
                }

                item = new ItemComprobante { Descripcion = articulo.Descripcion };
                CambiarArticulo(item, articulo, PrecioNetoCliente(tabla, articulo, cliente, c.Lista));
                c.Items.Add(item);
            }

            if (d.Cantidad < item.CantidadFacturada || d.CantidadConfirmada < item.CantidadFacturada)
            {
                return Invalido(campo, $"{item.Codigo}: ya se facturaron {item.CantidadFacturada.ToString("0.###", Cultura)}, no puede quedar menos.");
            }

            item.Cantidad = d.Cantidad;
            item.CantidadConfirmada = d.CantidadConfirmada;
            item.Bonificacion = d.Bonificacion;
            var precio = d.PrecioUnitario ?? PrecioMostrado(c, item);
            quedan.Add((item, new RenglonACalcular(item.Cantidad, precio, item.Bonificacion, item.AlicuotaIva, item.ImpuestoInterno)));
        }

        foreach (var borrado in existentes.Values)
        {
            if (borrado.CantidadFacturada > 0)
            {
                return Invalido("items", $"{borrado.Codigo}: ya se facturó una parte, no se puede borrar el renglón.");
            }

            c.Items.Remove(borrado);
            contexto.Remove(borrado);
        }

        var totales = CalculadoraComprobante.Calcular(conIva, quedan.Select(q => q.Calculo).ToList(), c.DescuentoPorcentaje,
            c.Flete + c.OtrasCuentas.Sum(o => o.Importe), c.DescuentoImporte);
        if (c.DescuentoImporte > totales.Subtotal)
        {
            return Invalido("items", $"La nota de pedido tiene un descuento de {Pesos(c.DescuentoImporte)}, que supera lo que queda ({Pesos(totales.Subtotal)}).");
        }

        if (c.DescuentoImporte > 0)
        {
            c.DescuentoPorcentaje = CalculadoraComprobante.PorcentajeDe(c.DescuentoImporte, totales.Subtotal);
        }

        for (var n = 0; n < quedan.Count; n++)
        {
            var item = quedan[n].Item;
            item.Linea = n + 1;
            item.PrecioUnitarioNeto = totales.Renglones[n].PrecioUnitarioNeto;
            item.TotalNeto = totales.Renglones[n].TotalNeto;
        }

        // Solo si el pedido crece o se vuelve a tildar el control: cargar lo preparado no se frena por una deuda posterior.
        if (c.ValidaCuentaCorriente && (totales.Total > totalAnterior || !validabaAntes))
        {
            // Lo ya facturado está en el saldo del cliente: se suma solo lo que falta.
            var falta = Comprobante.ParteSinFacturar(totales.Total, c.Items.Select(i => (i.Cantidad, i.CantidadFacturada, i.TotalNeto)));
            var otros = await contexto.SinFacturarAsync(cliente.Id, modoActual.Modo, ct, excluir: c.Id);
            if (await ExcesoDeCreditoAsync(cliente, falta, otros, Hoy, ct) is { } exceso)
            {
                return Invalido("validaCuentaCorriente", exceso);
            }
        }

        c.Neto = totales.Neto;
        c.Iva21 = totales.Iva21;
        c.Iva105 = totales.Iva105;
        c.Exento = totales.Exento;
        c.ImpuestosInternos = totales.ImpuestosInternos;
        c.Total = totales.Total;
        await contexto.SaveChangesAsync(ct);
        c.Items = c.Items.OrderBy(i => i.Linea).ToList();
        return Resultado<ComprobanteDto>.Ok(ADto(c, totales.Subtotal));

        static void CambiarArticulo(ItemComprobante item, Articulo articulo, decimal precioListaNeto)
        {
            item.ArticuloId = articulo.Id;
            item.Codigo = articulo.Codigo;
            item.Descripcion = articulo.Descripcion;
            item.AlicuotaIva = articulo.AlicuotaIva;
            item.ImpuestoInterno = articulo.ImpuestoInterno;
            item.GarantiaMeses = articulo.GarantiaMeses;
            item.PrecioListaNeto = precioListaNeto;
            item.PrecioUnitarioNeto = precioListaNeto;
        }
    }

    /// <summary>Anula una nota de pedido o un remito: lo que faltaba facturar deja de estar pendiente. Lo facturado queda.</summary>
    public async Task<Resultado<ComprobanteDto>> AnularAsync(Guid id, string? motivo = null, CancellationToken ct = default)
    {
        var c = await Visibles().Include(x => x.Items).Include(x => x.Pagos).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (c is null)
        {
            return Resultado<ComprobanteDto>.NoEncontrado();
        }

        if (!c.Tipo.EsPendienteDeFacturar())
        {
            return Invalido("id", "Solo se anulan notas de pedido y remitos. Una factura se corrige con una nota de crédito.");
        }

        if (modoActual.Modo == ModoTrabajo.Gris)
        {
            return Invalido("modo", "En modo gris no se modifican comprobantes.");
        }

        if (c.Anulado)
        {
            return Invalido("id", "Ya estaba anulado.");
        }

        if (motivo?.Trim().Length > 300)
        {
            return Invalido("motivo", "El motivo admite hasta 300 letras.");
        }

        c.Anulado = true;
        c.MotivoAnulacion = Limpio(motivo);
        c.AnuladoPor = usuarioActual.Nombre;
        c.AnuladoEn = reloj.GetUtcNow();
        await contexto.SaveChangesAsync(ct);
        var subtotal = CalculadoraComprobante.Calcular(CalculadoraComprobante.PreciosConIva(c.Circuito, c.Letra),
            c.Items.Select(i => new RenglonACalcular(i.Cantidad, PrecioMostrado(c, i), i.Bonificacion, i.AlicuotaIva)).ToList(), c.DescuentoPorcentaje).Subtotal;
        return Resultado<ComprobanteDto>.Ok(ADto(c, subtotal));
    }

    // La nota de pedido y el remito no muestran la letra: llevan una sola numeración, así no hay dos con el mismo número.
    private Task<long> ProximoNumeroAsync(Comprobante c, CancellationToken ct) =>
        contexto.TomarNumeroAsync(c.Circuito, c.Tipo.ToString(), c.Tipo.EsPendienteDeFacturar() ? "X" : c.Letra, c.PuntoVenta, ct);

    private Task<string?> MoverStockAsync(Articulo articulo, Comprobante comprobante, decimal cantidad, TablaPrecios tabla, CancellationToken ct) =>
        contexto.MoverStockAsync(articulo, new MovimientoStock
        {
            ArticuloId = articulo.Id,
            DepositoId = comprobante.DepositoId,
            Fecha = comprobante.Fecha,
            RegistradoEn = comprobante.RegistradoEn,
            Usuario = comprobante.Usuario,
            Motivo = comprobante.Tipo == TipoComprobante.NotaCredito ? MotivoMovimientoStock.DevolucionVenta : MotivoMovimientoStock.Venta,
            Cantidad = cantidad,
            CostoUnitario = Math.Round(tabla.CostoEnPesos(articulo), 4, MidpointRounding.AwayFromZero),
            ComprobanteId = comprobante.Id,
        }, ct);

    private async Task<IReadOnlyList<ArticuloVentaDto>> ADtoVentaAsync(
        List<Articulo> articulos, Cliente cliente, Guid? depositoId, CancellationToken ct, ListaPrecio? lista = null, string? texto = null)
    {
        var tabla = await precios.ObtenerAsync(ct);
        var ids = articulos.Select(a => a.Id).ToList();
        var stock = await contexto.Stock.AsNoTracking()
            .Where(s => ids.Contains(s.ArticuloId) && (depositoId == null || s.DepositoId == depositoId))
            .GroupBy(s => s.ArticuloId)
            .Select(g => new { Id = g.Key, Cantidad = g.Sum(s => s.Cantidad) })
            .ToDictionaryAsync(x => x.Id, x => x.Cantidad, ct);

        var comprometido = await contexto.ComprometidoAsync(ids, ct);
        var porRecibir = await contexto.PorRecibirAsync(ids, ct);
        var proveedores = await contexto.ProveedoresDeAsync(ids, ct);
        var descuentos = await contexto.DescuentosCliente.AsNoTracking().Where(d => d.ClienteId == cliente.Id).ToListAsync(ct);
        return articulos.Select(a =>
            {
                var neto = PrecioNetoCliente(tabla, a, cliente, lista);
                var proveedor = proveedores[a.Id].DelTexto(texto);
                return new ArticuloVentaDto(a.Id, a.Codigo, a.Descripcion, a.Marca?.Nombre, a.Ubicacion, stock.GetValueOrDefault(a.Id),
                    neto, CalculadoraComprobante.Redondear(neto * (1 + a.AlicuotaIva.Porcentaje() / 100m)), a.AlicuotaIva.ToString(),
                    a.DescuentoMaximo(lista ?? cliente.Lista), a.PermiteStockNegativo, comprometido.GetValueOrDefault(a.Id),
                    a.Rubro?.Nombre, a.Familia?.Nombre, a.ImpuestoInterno, a.GarantiaMeses, a.CostoModificadoEn, porRecibir.GetValueOrDefault(a.Id),
                    proveedor?.RazonSocial, a.FotoCargadaEn is not null,
                    DescuentoCliente.Para(descuentos, a.Id, a.MarcaId, a.RubroId), proveedor?.CodigoArticulo);
            })
            .ToList();
    }

    /// <summary>Precio sin IVA de la lista del cliente, con su descuento o recargo.</summary>
    /// <param name="lista">Otra lista para este comprobante: el descuento o recargo del cliente es de su lista, así que no se aplica.</param>
    private static decimal PrecioNetoCliente(TablaPrecios tabla, Articulo articulo, Cliente cliente, ListaPrecio? lista = null) =>
        lista is { } l && l != cliente.Lista
            ? CalculadoraComprobante.Redondear(tabla.PrecioNeto(articulo, l))
            : CalculadoraComprobante.Redondear(tabla.PrecioNeto(articulo, cliente.Lista) * cliente.Coeficiente);

    private static decimal PrecioMostrado(Comprobante c, ItemComprobante i) =>
        PrecioMostrado(CalculadoraComprobante.PreciosConIva(c.Circuito, c.Letra), i);

    private static decimal PrecioMostrado(bool conIva, ItemComprobante i) =>
        conIva
            ? CalculadoraComprobante.Redondear(i.PrecioUnitarioNeto * (1 + i.AlicuotaIva.Porcentaje() / 100m))
            : i.PrecioUnitarioNeto;

    private static ComprobanteDto ADto(Comprobante c, decimal subtotal)
    {
        var conIva = CalculadoraComprobante.PreciosConIva(c.Circuito, c.Letra);
        return new ComprobanteDto(
            c.Id, c.Circuito.ToString(), c.Tipo.ToString(), c.Tipo.Nombre(c.Circuito), c.Letra, c.PuntoVenta, c.Numero, c.NumeroCompleto,
            c.Fecha, c.RegistradoEn, c.Usuario, c.Vendedor, c.ClienteId, c.ClienteCodigo, c.RazonSocial, c.Cuit, c.CondicionIva.ToString(),
            c.Lista.ToString(), conIva, c.DescuentoPorcentaje, subtotal, c.Neto, c.Iva21, c.Iva105, c.Exento, c.Total, c.ImporteCuentaCorriente,
            c.ComprobanteAsociadoId, c.Observaciones, c.Cae,
            c.Items.OrderBy(i => i.Linea).Select(i =>
            {
                var precio = PrecioMostrado(c, i);
                return new ItemComprobanteDto(i.Linea, i.ArticuloId, i.Codigo, i.Descripcion, i.Cantidad, precio, i.Bonificacion,
                    CalculadoraComprobante.Redondear(i.Cantidad * precio * (1 - i.Bonificacion / 100m)), i.AlicuotaIva.ToString(),
                    i.Id, i.CantidadFacturada, i.CantidadConfirmada, i.ImpuestoInterno, i.GarantiaMeses);
            }).ToList(),
            c.Pagos.Select(p => new PagoComprobanteDto(p.Medio.ToString(), p.Importe, p.Detalle, p.Numero, p.Cuotas, p.MontoDolares, p.Cotizacion, p.Fecha)).ToList(),
            c.CondicionVenta.ToString(), c.Flete, c.FechaVencimiento, c.Bultos, Moneda: c.Moneda.ToString(), Cotizacion: c.Cotizacion,
            ClaseComprobante: c.ClaseComprobante, CuentaContable: c.CuentaContable, Transporte: c.Transporte, ImpuestosInternos: c.ImpuestosInternos,
            OtrasCuentas: c.OtrasCuentas.Select(o => new OtraCuentaDto(o.Cuenta, o.Importe)).ToList(),
            CamposDinamicos: c.CamposDinamicos.Select(d => new CampoDinamicoDto(d.Nombre, d.Valor)).ToList(),
            FechaEntrega: c.FechaEntrega, Prioridad: c.Prioridad, Anulado: c.Anulado,
            MotivoAnulacion: c.MotivoAnulacion, AnuladoPor: c.AnuladoPor, AnuladoEn: c.AnuladoEn, DescuentoImporte: c.DescuentoImporte,
            ValidaCuentaCorriente: c.ValidaCuentaCorriente, CaeVencimiento: c.CaeVencimiento, CaePendiente: c.CaePendiente, MensajeArca: c.MensajeArca);
    }

    /// <summary>
    /// El aviso si <paramref name="importe"/> hace que el cliente supere su límite, o null si entra. Los cheques sin
    /// cobrar y los otros pedidos sin facturar (<paramref name="sinFacturar"/>) también ocupan límite.
    /// </summary>
    private async Task<string?> ExcesoDeCreditoAsync(Cliente cliente, decimal importe, decimal sinFacturar, DateOnly fecha, CancellationToken ct)
    {
        if (importe <= 0 || !cliente.CuentaCorriente || cliente.LimiteCredito is not { } limite)
        {
            return null;
        }

        var (debe, cheques) = await contexto.SaldoClienteAsync(cliente.Id, modoActual.Modo, fecha, ct);
        var saldo = debe + cheques;
        var exceso = saldo + sinFacturar + importe - limite;
        var otros = sinFacturar > 0 ? $", tiene {Pesos(sinFacturar)} en pedidos sin facturar" : "";
        return exceso <= Tolerancia ? null
            : $"Supera el límite de crédito del cliente en {Pesos(exceso)}: debe {Pesos(saldo)}{otros}, esto suma {Pesos(importe)} y el límite es {Pesos(limite)}. Para hacerlo igual, destildá \"Valida cuenta corriente\".";
    }

    private static string? Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    /// <summary>"_" y "\\" se buscan como letras; "%" queda como comodín.</summary>
    private static string Escapar(string texto) => Busqueda.Escapar(texto);

    private static bool CodigoValidoComoNumero(string texto, out long numero)
    {
        numero = 0;
        return Articulo.CodigoValido(texto) && long.TryParse(texto, out numero);
    }

    private static decimal? Minimo(decimal? a, decimal? b) => a is null ? b : b is null ? a : Math.Min(a.Value, b.Value);

    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-AR");

    private static string Pesos(decimal importe) => importe.ToString("C2", Cultura);

    private static Resultado<ComprobanteDto> Invalido(string campo, string mensaje) => Resultado<ComprobanteDto>.Invalido(campo, mensaje);
}
