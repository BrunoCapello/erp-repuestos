using System.Globalization;
using System.Text.Json;
using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Contratos.Clientes;
using ErpRepuestos.Contratos.Compras;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Contratos.Inventario;
using ErpRepuestos.Contratos.Tesoreria;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Clientes;
using ErpRepuestos.Domain.Ventas;

namespace ErpRepuestos.Client.Impresion;

/// <summary>Pasa cada comprobante a un <see cref="Impreso"/>, con las plantillas que ofrece cada uno.</summary>
public static class ArmadorImpresos
{
    public const string NoValido = "DOCUMENTO NO VÁLIDO COMO FACTURA";

    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-AR");

    /// <summary>Las plantillas del comprobante; la primera es la de siempre.</summary>
    public static IReadOnlyList<string> Plantillas(ParaImprimirDto d) => d switch
    {
        { Venta.Tipo: "NotaPedido" } => ["Nota de pedido", "Nota de pedido - pendientes"],
        { Venta.Tipo: "Remito" } => ["Remito", "Remito con precios"],
        { Venta: { } v } => [v.Nombre],
        { Compra.Tipo: "OrdenCompra" } => ["Orden de compra", "Orden de compra sin precios"],
        { Compra: { } c } => [c.Nombre],
        { EsPago: true } => ["Orden de pago"],
        _ => ["Recibo"],
    };

    public static Impreso Armar(ParaImprimirDto d, int plantilla = 0) => d switch
    {
        { Venta: { } venta } => DeVenta(d, venta, plantilla),
        { Compra: { } compra } => DeCompra(d, compra, plantilla),
        { Recibo: { } recibo } => DeRecibo(d, recibo),
        _ => throw new ArgumentException("No hay ningún comprobante para imprimir.", nameof(d)),
    };

    /// <summary>El listado de la pantalla de clientes, con los filtros que tenía puestos.</summary>
    public static Impreso ListadoClientes(EmpresaDto empresa, IReadOnlyList<ClienteResumenDto> clientes, string filtro) => new(
        empresa, "Listado de clientes", "", null, null,
        [new("Fecha", DateTime.Today.ToString("dd/MM/yyyy", Cultura)), new("Clientes", clientes.Count.ToString(Cultura))],
        "Filtros", [new("Se listan", filtro)], [],
        [
            new("Clientes",
                [new("Código", 0.7f), new("Razón social", 2.6f), new("CUIT", 1.55f), new("Dirección", 2.1f), new("Teléfono", 1.4f), new("Localidad", 1.5f)],
                clientes.Select(c => new[]
                {
                    c.Codigo, c.RazonSocial, VistaModelos.ClientesViewModel.FormatoCuit(c.Cuit) ?? "", c.Direccion ?? "", c.Telefono ?? "", c.Localidad ?? "",
                }).ToList()),
        ],
        [], []);

    /// <summary>Lista de precios para el cliente: sin costo, sin porcentaje y sin proveedor.</summary>
    public static Impreso ListaPrecios(EmpresaDto empresa, VistaModelos.ListaParaImprimir lista)
    {
        var iva = lista.ConIva ? "con IVA" : "sin IVA";
        var columnas = new (string Clave, string Nombre, Func<PreciosDto, decimal> Precio)[]
        {
            ("Publico", "Público", p => lista.ConIva ? p.PublicoFinal : p.PublicoNeto),
            ("Mecanicos", "Mecánicos", p => lista.ConIva ? p.MecanicosFinal : p.MecanicosNeto),
            ("Mayorista", "Mayorista", p => lista.ConIva ? p.MayoristaFinal : p.MayoristaNeto),
        }.Where(c => lista.Lista == "Todas" || c.Clave == lista.Lista).ToList();
        var una = columnas.Count == 1;
        return new(
            empresa, una ? $"Lista de precios {columnas[0].Nombre.ToLower(Cultura)}" : "Lista de precios", "", null, $"Precios en pesos, {iva}",
            [new("Fecha", DateTime.Today.ToString("dd/MM/yyyy", Cultura)), new("Artículos", lista.Articulos.Count.ToString("N0", Cultura))],
            "Contenido", [new("Se listan", lista.Filtro.Length == 0 ? "todos los artículos" : lista.Filtro)], [],
            [
                new("Artículos",
                    [new("Código", 0.7f), new("Descripción", una ? 3.8f : 3.2f), new("Marca", 1.1f),
                        .. columnas.Select(c => new ColumnaImpresa(una ? $"Precio {iva}" : c.Nombre, una ? 1.2f : 1f, true))],
                    lista.Articulos.Select(a => (string[])[a.Codigo, a.Descripcion, a.Marca ?? "", .. columnas.Select(c => c.Precio(a.Precios).ToString("N2", Cultura))]).ToList()),
            ],
            [], ["Precios sujetos a cambio sin previo aviso."]);
    }

    /// <summary>La consulta de stock en papel, sin costos. Con <paramref name="bajoMinimo"/> agrega el mínimo y lo que falta.</summary>
    public static Impreso ListadoStock(EmpresaDto empresa, IReadOnlyList<StockArticuloDto> articulos, bool bajoMinimo, string filtro) => new(
        empresa, bajoMinimo ? "Stock bajo mínimo" : "Listado de stock", "", null, null,
        [new("Fecha", DateTime.Today.ToString("dd/MM/yyyy", Cultura)), new("Artículos", articulos.Count.ToString("N0", Cultura))],
        "Filtros", [new("Se listan", filtro)], [],
        [
            new("Artículos",
                [new("Código", 0.7f), new("Cód. origen", 1.1f), new("Descripción", 3f), new("Proveedor", 1.5f), new("Stock", 0.7f, true),
                    .. bajoMinimo ? new ColumnaImpresa[] { new("Mínimo", 0.75f, true), new("Faltan", 0.7f, true) } : [], new("En tránsito", 0.95f, true)],
                articulos.Select(a => (string[])[a.Codigo, a.CodigoProveedor ?? "", a.Descripcion, a.Proveedor ?? "", Unidades(a.Stock),
                    .. bajoMinimo ? new[] { Unidades(a.Minimo), Unidades(a.Faltan) } : [], Unidades(a.EnTransito)]).ToList()),
        ],
        [], []);

    private static string Unidades(decimal cantidad) => cantidad.ToString("#,0.###", Cultura);

    /// <summary>La historia de un cheque de terceros, con los mismos bloques que la pantalla.</summary>
    public static Impreso SeguimientoCheque(EmpresaDto empresa, VistaModelos.HistoriaCheque h)
    {
        var c = h.Cheque;
        var datos = new List<DatoImpreso> { new("Fecha", Dia(c.FechaCheque)) };
        Agregar(datos, "Clearing", c.Datos.FechaClearing);
        var titular = new List<DatoImpreso>();
        Agregar(titular, "Titular", c.Datos.Titular);
        Agregar(titular, "CUIT", VistaModelos.ClientesViewModel.FormatoCuit(c.Datos.Cuit));
        Agregar(titular, "Cuenta", c.Datos.NumeroCuenta);

        var ingreso = new List<string[]> { new[] { "Fecha", Dia(c.FechaIngreso) }, new[] { "Cliente", h.Cliente } };
        if (c.Origen is not null)
        {
            ingreso.Add(["Comprobante", c.Origen]);
        }

        var aplicacion = new List<string[]>();
        if (h.Salio)
        {
            aplicacion.Add(["Fecha", h.Dato.FechaSalida is { } f ? Dia(f) : ""]);
            aplicacion.Add([h.RotuloDestinatario, h.Dato.Destinatario!]);
        }

        if (h.ConPago)
        {
            aplicacion.Add(["Comprobante", h.Dato.ComprobanteSalida!]);
        }

        aplicacion.Add(["Rechazado", h.Rechazado ? $"SI · {h.DetalleRechazo}" : "NO"]);
        return new Impreso(empresa, "SEGUIMIENTO DE CHEQUE", c.NumeroCompleto, null, null, datos, "CHEQUE",
        [new("Banco", h.Banco), new("Sucursal", h.Sucursal), new("Tipo", h.Tipo)], titular,
        [
            new("INGRESO A CARTERA", [new("Tipo de ingreso", 25), new(h.TipoIngreso, 75)], ingreso),
            new("COMPROBANTES IMPUTADOS", [new("Fecha", 12), new("Tipo", 26), new("Número", 24), new("Total", 18, true), new("Pagado", 18, true)],
                h.Dato.Imputados.Select(i => new[] { Dia(i.Fecha), i.Tipo, i.Numero, Pesos(i.Total), Pesos(i.Pagado) }).ToList()),
            new("APLICACIÓN", [new("Tipo de aplicación", 25), new(h.Aplicacion, 75)], aplicacion),
        ],
        [new("IMPORTE", Pesos(c.Importe), true)], string.IsNullOrWhiteSpace(c.Observaciones) ? [] : [c.Observaciones]);
    }

    private static Impreso DeVenta(ParaImprimirDto d, ComprobanteDto c, int plantilla)
    {
        var pedido = c.Tipo == nameof(TipoComprobante.NotaPedido);
        var remito = c.Tipo == nameof(TipoComprobante.Remito);
        var fiscal = !pedido && !remito;
        var pendientes = pedido && plantilla == 1;
        var conPrecios = !remito || plantilla == 1;

        // En la nota de pedido el código va pelado: la usa quien junta la mercadería, que lo busca así.
        string Codigo(ItemComprobanteDto i) => i.Codigo is null ? "" : pedido ? i.Codigo : d.Empresa.PrefijoCodigo + i.Codigo;
        var items = c.Items.Select(i => (Item: i, Cantidad: pendientes ? i.Cantidad - i.CantidadFacturada : i.Cantidad))
            .Where(x => !pendientes || x.Cantidad > 0).ToList();
        var conBonificacion = conPrecios && items.Any(x => x.Item.Bonificacion != 0);

        var columnas = new List<ColumnaImpresa> { new("Código", 11) };
        if (pedido)
        {
            columnas.Add(new("Ubic.", 8));
        }

        columnas.Add(new("Descripción", 45));
        columnas.Add(new("Cantidad", 10, true));
        if (conPrecios)
        {
            columnas.Add(new("P. unitario", 14, true));
        }

        if (conBonificacion)
        {
            columnas.Add(new("% Bon.", 8, true));
        }

        if (conPrecios && !pendientes)
        {
            columnas.Add(new("Total", 15, true));
        }

        var filas = items.Select(x =>
        {
            var fila = new List<string> { Codigo(x.Item) };
            if (pedido)
            {
                fila.Add(x.Item.ArticuloId is { } id ? d.Ubicaciones.GetValueOrDefault(id, "") : "");
            }

            fila.Add(x.Item.Descripcion + (x.Item.GarantiaMeses is > 0 and var g ? $" (garantía {g} {(g == 1 ? "mes" : "meses")})" : ""));
            fila.Add(Cantidad(x.Cantidad));
            if (conPrecios)
            {
                fila.Add(Pesos(x.Item.PrecioUnitario));
            }

            if (conBonificacion)
            {
                fila.Add(x.Item.Bonificacion == 0 ? "" : x.Item.Bonificacion.ToString("0.##", Cultura));
            }

            if (conPrecios && !pendientes)
            {
                fila.Add(Pesos(x.Item.Total));
            }

            return fila.ToArray();
        }).ToList();

        var totales = new List<TotalImpreso>();
        if (conPrecios && !pendientes)
        {
            var subtotal = c.Items.Sum(i => i.Total);
            var descuento = c.DescuentoImporte != 0 ? Math.Sign(subtotal) * c.DescuentoImporte : subtotal * c.DescuentoPorcentaje / 100m;
            var tituloDescuento = c.DescuentoImporte != 0 ? "Descuento" : $"Descuento {c.DescuentoPorcentaje.ToString("0.##", Cultura)} %";
            if (c.PreciosConIva)
            {
                // Con IVA incluido no se discrimina: del subtotal se llega al total sin mencionarlo.
                if (c.DescuentoPorcentaje != 0 || c.Flete != 0 || c.ImpuestosInternos != 0 || c.OtrasCuentas is { Count: > 0 })
                {
                    totales.Add(new("Subtotal", Pesos(c.Items.Sum(i => i.Total))));
                }

                Agregar(totales, tituloDescuento, -descuento);
            }
            else
            {
                Agregar(totales, tituloDescuento, -descuento);
            }

            Agregar(totales, "Flete", c.Flete);
            foreach (var cuenta in c.OtrasCuentas ?? [])
            {
                Agregar(totales, cuenta.Cuenta, cuenta.Importe);
            }

            if (!c.PreciosConIva)
            {
                totales.Add(new("Neto gravado", Pesos(c.Neto)));
                Agregar(totales, "Exento", c.Exento);
                Agregar(totales, "IVA 21 %", c.Iva21);
                Agregar(totales, "IVA 10,5 %", c.Iva105);
            }

            Agregar(totales, "Impuestos internos", c.ImpuestosInternos);
            totales.Add(new("TOTAL", Pesos(c.Total), true));
        }
        else if (!conPrecios || pendientes)
        {
            totales.Add(new("Unidades", Cantidad(items.Sum(x => x.Cantidad)), true));
        }

        var datos = new List<DatoImpreso> { new("Fecha", Dia(c.Fecha)), new("Vendedor", c.Vendedor) };
        Agregar(datos, "Entrega", c.FechaEntrega);
        if (fiscal)
        {
            datos.Add(new("Condición", c.CondicionVenta == nameof(CondicionVenta.CuentaCorriente) ? "Cuenta corriente" : "Contado"));
            if (c.CondicionVenta == nameof(CondicionVenta.CuentaCorriente))
            {
                Agregar(datos, "Vence", c.FechaVencimiento);
            }
        }

        Agregar(datos, "Transporte", c.Transporte);
        Agregar(datos, "Bultos", c.Bultos?.ToString(Cultura));
        if (pedido || remito)
        {
            Agregar(datos, "Depósito", d.Deposito);
        }

        var notas = new List<string>();
        foreach (var campo in c.CamposDinamicos ?? [])
        {
            notas.Add($"{campo.Nombre}: {campo.Valor}");
        }

        if (fiscal && c.Pagos.Count > 0)
        {
            notas.Add("Pago: " + string.Join(" · ", c.Pagos.Select(p => $"{NombreMedio(p.Medio)} {Pesos(p.Importe)}")));
        }

        if (c is { Moneda: "Dolares", Cotizacion: > 0 and { } cotizacion } && conPrecios)
        {
            notas.Add($"Equivale a U$S {(c.Total / cotizacion).ToString("N2", Cultura)} (cotización {Pesos(cotizacion)}).");
        }

        if (!string.IsNullOrWhiteSpace(c.Observaciones))
        {
            notas.Add(c.Observaciones);
        }

        var enBlanco = c.Circuito == nameof(Circuito.Blanco);
        var cae = fiscal && enBlanco ? c.Cae : null;
        if (fiscal && enBlanco)
        {
            NotasFiscales(c, notas);
        }

        return new Impreso(d.Empresa, (pendientes ? "Nota de pedido - pendientes" : c.Nombre).ToUpper(Cultura), Numero(c.NumeroCompleto),
            fiscal && enBlanco ? c.Letra : "X", cae is null ? NoValido : null, datos, "CLIENTE", TitularIzquierda(d.Titular), TitularDerecha(d.Titular),
            [new TablaImpresa("DETALLE", columnas, filas)], totales, notas, remito ? "Recibí conforme (firma, aclaración y DNI)" : null, c.Anulado,
            cae is null ? null : Autorizacion(d, c, cae));
    }

    /// <summary>Lo que la ley obliga a escribir en cada letra.</summary>
    private static void NotasFiscales(ComprobanteDto c, List<string> notas)
    {
        if (c.CaePendiente)
        {
            notas.Add("Pendiente de autorización de ARCA (CAE).");
        }

        if (c.Letra != "A")
        {
            notas.Add("Régimen de Transparencia Fiscal al Consumidor (Ley 27.743)");
            notas.Add($"IVA Contenido: {Pesos(c.Iva21 + c.Iva105)}");
            notas.Add($"Otros Impuestos Nacionales Indirectos: {Pesos(c.ImpuestosInternos)}");
        }
        else if (c.CondicionIva == nameof(CondicionIva.Monotributo))
        {
            notas.Add("El crédito fiscal discriminado en el presente comprobante, sólo podrá ser computado a efectos del Régimen de Sostenimiento "
                + "e Inclusión Fiscal para Pequeños Contribuyentes de la Ley Nº 27.618.");
        }
    }

    /// <summary>El QR lleva los datos del comprobante en JSON y base 64, con el formato que publica ARCA (RG 4892/2020).</summary>
    private static AutorizacionImpresa Autorizacion(ParaImprimirDto d, ComprobanteDto c, string cae)
    {
        var tipo = CodigosArca.Tipo(Enum.Parse<TipoComprobante>(c.Tipo), c.Letra);
        var (tipoDocumento, documento) = CodigosArca.Documento(c.Cuit, d.Titular.Documento);
        var datos = JsonSerializer.SerializeToUtf8Bytes(new
        {
            ver = 1,
            fecha = c.Fecha.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            cuit = long.Parse(d.Empresa.Cuit ?? "0", CultureInfo.InvariantCulture),
            ptoVta = c.PuntoVenta,
            tipoCmp = tipo,
            nroCmp = c.Numero,
            importe = Math.Abs(c.Total),
            moneda = "PES",
            ctz = 1,
            tipoDocRec = tipoDocumento,
            nroDocRec = documento,
            tipoCodAut = "E",
            codAut = long.Parse(cae, CultureInfo.InvariantCulture),
        });
        return new AutorizacionImpresa(tipo.ToString("00", CultureInfo.InvariantCulture), "https://www.arca.gob.ar/fe/qr/?p=" + Convert.ToBase64String(datos),
            ["Comprobante autorizado por ARCA", $"CAE N.º: {cae}", $"Vto. de CAE: {c.CaeVencimiento?.ToString("dd/MM/yyyy", Cultura)}"]);
    }

    private static Impreso DeCompra(ParaImprimirDto d, CompraDto c, int plantilla)
    {
        var orden = c.Tipo == "OrdenCompra";
        var conPrecios = !orden || plantilla == 0;
        var signo = c.Moneda == "Dolares" ? "U$S " : "$ ";
        string Importe(decimal x) => signo + x.ToString("N2", Cultura);

        var conBonificacion = conPrecios && c.Items.Any(i => i.Bonificacion != 0);
        var columnas = new List<ColumnaImpresa> { new("Código", 11), new("Descripción", 45), new("Cantidad", 10, true) };
        if (conPrecios)
        {
            columnas.Add(new("P. unitario", 14, true));
            if (conBonificacion)
            {
                columnas.Add(new("% Bon.", 8, true));
            }

            columnas.Add(new("Total", 15, true));
        }

        var filas = c.Items.Select(i =>
        {
            var fila = new List<string> { i.Codigo ?? "", i.Descripcion, Cantidad(i.Cantidad) };
            if (conPrecios)
            {
                fila.Add(Importe(i.PrecioUnitario));
                if (conBonificacion)
                {
                    fila.Add(i.Bonificacion == 0 ? "" : i.Bonificacion.ToString("0.##", Cultura));
                }

                fila.Add(Importe(i.Total));
            }

            return fila.ToArray();
        }).ToList();

        var totales = new List<TotalImpreso>();
        if (conPrecios)
        {
            void Agregar(string titulo, decimal importe)
            {
                if (importe != 0)
                {
                    totales.Add(new(titulo, Importe(importe)));
                }
            }

            Agregar($"Descuento {c.DescuentoPorcentaje.ToString("0.##", Cultura)} %", -c.Items.Sum(i => i.Total) * c.DescuentoPorcentaje / 100m);
            if (c.DiscriminaIva)
            {
                Agregar("Neto gravado", c.Neto);
                Agregar("Exento", c.Exento);
                Agregar("IVA", c.Iva);
            }

            Agregar("Impuestos internos", c.ImpuestosInternos);
            Agregar("Percepción IVA", c.PercepcionIva);
            Agregar("Percepción IIBB", c.PercepcionIibb);
            Agregar("Otros", c.Otros);
            totales.Add(new("TOTAL", Importe(c.Total), true));
        }
        else
        {
            totales.Add(new("Unidades", Cantidad(c.Items.Sum(i => i.Cantidad)), true));
        }

        var datos = new List<DatoImpreso> { new("Fecha", Dia(c.Fecha)), new("Responsable", c.Usuario) };
        Agregar(datos, "Entrega", c.FechaEntrega);
        Agregar(datos, "Atención", c.Atencion);
        Agregar(datos, "Transporte", c.Transporte);
        Agregar(datos, "Entregar en", orden ? d.Deposito : null);

        var notas = new List<string>();
        if (c is { Moneda: "Dolares", Cotizacion: { } cotizacion } && conPrecios)
        {
            notas.Add($"Cotización pactada: {Pesos(cotizacion)} por dólar.");
        }

        if (!string.IsNullOrWhiteSpace(c.Observaciones))
        {
            notas.Add(c.Observaciones);
        }

        return new Impreso(d.Empresa, c.Nombre.ToUpper(Cultura), Numero(c.NumeroCompleto), orden ? null : c.Letra, orden ? null : "COPIA INTERNA", datos,
            "PROVEEDOR", TitularIzquierda(d.Titular), TitularDerecha(d.Titular), [new TablaImpresa("DETALLE", columnas, filas)], totales, notas,
            Anulado: c.Anulado);
    }

    private static Impreso DeRecibo(ParaImprimirDto d, ReciboDto r)
    {
        var tablas = new List<TablaImpresa>
        {
            new("COMPROBANTES QUE SE PAGAN",
                [new("Comprobante", 50), new("Importe", 20, true), new("Descuento", 20, true)],
                r.Aplicaciones.Select(a => new[] { a.Comprobante, Pesos(a.Importe), a.Descuento == 0 ? "" : Pesos(a.Descuento) })
                    .Concat(r.ACuenta == 0 ? [] : [["A cuenta", Pesos(r.ACuenta), ""]]).ToList()),
            new("FORMA DE PAGO",
                [new("Medio", 22), new("Detalle", 34), new("Número", 16), new("Fecha", 12), new("Importe", 18, true)],
                r.Pagos.Select(p => new[]
                {
                    NombreMedio(p.Medio),
                    p.MontoDolares is { } dolares ? $"U$S {dolares.ToString("N2", Cultura)} a {Pesos(p.Cotizacion ?? 0)}" : p.Detalle ?? "",
                    p.Numero ?? "", p.Fecha is { } f ? Dia(f) : "", Pesos(p.Importe),
                }).ToList()),
        };
        var datos = new List<DatoImpreso> { new("Fecha", Dia(r.Fecha)), new(d.EsPago ? "Responsable" : "Cobrador", r.Cobrador ?? r.Usuario) };
        var totales = new List<TotalImpreso>();
        Agregar(totales, "Descuento", r.Descuento);
        totales.Add(new("TOTAL", Pesos(r.Total), true));
        return new Impreso(d.Empresa, d.EsPago ? "ORDEN DE PAGO" : "RECIBO", Numero(r.NumeroCompleto), "X", NoValido, datos,
            d.EsPago ? "PROVEEDOR" : "CLIENTE", TitularIzquierda(d.Titular), TitularDerecha(d.Titular), tablas, totales,
            string.IsNullOrWhiteSpace(r.Observaciones) ? [] : [r.Observaciones], d.EsPago ? "Recibí conforme (firma, aclaración y DNI)" : "Firma y aclaración", r.Anulado);
    }

    private static List<DatoImpreso> TitularIzquierda(DatosTitularDto t)
    {
        var datos = new List<DatoImpreso> { new("R. social", $"{t.Codigo} - {t.RazonSocial}") };
        Agregar(datos, "Dirección", t.Direccion);
        Agregar(datos, "Localidad", string.Join(" - ", new[] { t.Localidad, t.Provincia }.Where(x => !string.IsNullOrWhiteSpace(x))));
        datos.Add(new("Condición IVA", NombreCondicion(t.CondicionIva)));
        return datos;
    }

    private static List<DatoImpreso> TitularDerecha(DatosTitularDto t)
    {
        var datos = new List<DatoImpreso>();
        Agregar(datos, "CUIT", FormatoCuit(t.Cuit));
        Agregar(datos, "C.P.", t.CodigoPostal);
        Agregar(datos, "Teléfono", t.Telefono);
        return datos;
    }

    public static string NombreCondicion(string condicion) => condicion switch
    {
        "ResponsableInscripto" => "Responsable inscripto",
        "ConsumidorFinal" => "Consumidor final",
        "Exento" => "IVA exento",
        _ => condicion,
    };

    public static string? FormatoCuit(string? cuit) => cuit is { Length: 11 } ? $"{cuit[..2]}-{cuit[2..10]}-{cuit[10..]}" : cuit;

    private static string NombreMedio(string medio) => Enum.TryParse<MedioPago>(medio, out var m) ? m.Nombre() : medio;

    /// <summary>"FB 0005-00000123" → "0005-00000123": la letra y el tipo ya van en el título.</summary>
    private static string Numero(string completo) => completo[(completo.LastIndexOf(' ') + 1)..];

    private static string Pesos(decimal x) => "$ " + x.ToString("N2", Cultura);

    private static string Cantidad(decimal x) => x.ToString("#,0.###", Cultura);

    private static string Dia(DateOnly d) => d.ToString("dd/MM/yyyy", Cultura);

    private static void Agregar(List<TotalImpreso> totales, string titulo, decimal importe)
    {
        if (importe != 0)
        {
            totales.Add(new(titulo, Pesos(importe)));
        }
    }

    private static void Agregar(List<DatoImpreso> datos, string titulo, string? valor)
    {
        if (!string.IsNullOrWhiteSpace(valor))
        {
            datos.Add(new(titulo, valor));
        }
    }

    private static void Agregar(List<DatoImpreso> datos, string titulo, DateOnly? dia) => Agregar(datos, titulo, dia is { } d ? Dia(d) : null);
}
