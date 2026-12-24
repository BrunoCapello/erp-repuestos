using System.Globalization;
using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Domain.Clientes;
using ErpRepuestos.Domain.Ventas;
using ErpRepuestos.Infrastructure.Migracion;
using FirebirdSql.Data.FirebirdClient;

namespace ErpRepuestos.Importador;

/// <summary>
/// Lee la base de Flexxus (Firebird). Solo lee: no cambia nada en el origen.
/// El código visible del artículo es CODIGOPARTICULAR; CODIGOARTICULO es interno de Flexxus.
/// Listas de Flexxus: 1 = público, 2 = mecánicos y 3 = mayorista (MARGEN1, MARGEN2 y MARGEN3). La 4 no se migra como lista.
/// Clientes: lista 1 → pública, 2 → mecánicos, 3 y 4 → mayorista.
/// La ubicación es el subdepósito del artículo (SUBDEPOSITOS, ej. "10D").
/// Descuento máximo por lista: DTOMAXIMO1 (público), DTOMAXIMO2 (mecánicos) y DTOMAXIMO3 (mayorista).
/// El PPP de Flexxus (PRECIOPPP) no se trae: no coincide con el costo actual y se recalcula con las compras.
/// </summary>
/// <param name="cadenaCompras">La segunda base (DB-MLT), que tiene más compras y ningún maestro. Se usa para la fecha del último ingreso y para los saldos en negro.</param>
public sealed class LectorFlexxus(string cadenaConexion, string? cadenaCompras = null)
{
    // Los textos de Flexxus vienen en la página de códigos de Windows (WIN1252), que .NET no trae cargada de fábrica.
    static LectorFlexxus() => System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);

    public async Task<DatosOrigen> LeerAsync(CancellationToken ct = default)
    {
        await using var conexion = new FbConnection(cadenaConexion);
        await conexion.OpenAsync(ct);
        await using var transaccion = await conexion.BeginTransactionAsync(
            new FbTransactionOptions { TransactionBehavior = FbTransactionBehavior.Read | FbTransactionBehavior.Concurrency }, ct);

        const string sql = """
            SELECT a.CODIGOPARTICULAR, a.DESCRIPCION, r.DESCRIPCION, m.DESCRIPCION, a.CODIGOMONEDA, a.PRECIOCOMPRA,
                   a.MARGEN1, a.MARGEN3, a.ACTIVO, a.PERMITESTOCKNEGATIVO, a.STOCKMINIMO,
                   (SELECT SUM(s.STOCKACTUAL) FROM STOCK s WHERE s.CODIGOARTICULO = a.CODIGOARTICULO),
                   sd.DESCRIPCIONSUBDEPOSITO, a.MARGEN2,
                   a.DTOMAXIMO1, a.DTOMAXIMO3, a.DTOMAXIMO2, a.CANTIDADOPTIMACOMPRA, a.STOCKMAXIMO
            FROM ARTICULOS a
            LEFT JOIN SUBDEPOSITOS sd ON sd.CODIGOSUBDEPOSITO = a.CODIGOSUBDEPOSITO
            LEFT JOIN RUBROS r ON r.CODIGORUBRO = a.CODIGORUBRO
            LEFT JOIN MARCAS m ON m.CODIGOMARCA = a.CODIGOMARCA
            """;
        var articulos = new List<ArticuloOrigen>();
        await using (var comando = new FbCommand(sql, conexion, transaccion))
        await using (var lector = await comando.ExecuteReaderAsync(ct))
        {
            while (await lector.ReadAsync(ct))
            {
                articulos.Add(new ArticuloOrigen(
                    Texto(lector, 0) ?? "",
                    Texto(lector, 1) ?? "",
                    Texto(lector, 2),
                    Texto(lector, 3),
                    string.Equals(Texto(lector, 4), "DOLARES", StringComparison.OrdinalIgnoreCase) ? Moneda.Dolares : Moneda.Pesos,
                    Numero(lector, 5) ?? 0,
                    Numero(lector, 6),
                    Numero(lector, 7),
                    (Numero(lector, 8) ?? 1) != 0,
                    (Numero(lector, 9) ?? 1) != 0,
                    Numero(lector, 10) ?? 0,
                    Numero(lector, 11) ?? 0,
                    Texto(lector, 12),
                    Numero(lector, 13),
                    Numero(lector, 14),
                    Numero(lector, 15),
                    Numero(lector, 16),
                    Numero(lector, 17) ?? 0,
                    Numero(lector, 18) ?? 0));
            }
        }

        decimal? cotizacion;
        await using (var comando = new FbCommand("SELECT CAMBIO FROM MONEDAS WHERE CODIGOMONEDA = 'DOLARES'", conexion, transaccion))
        {
            cotizacion = await comando.ExecuteScalarAsync(ct) is { } v and not DBNull ? Convert.ToDecimal(v, CultureInfo.InvariantCulture) : null;
        }

        const string sqlClientes = """
            SELECT c.CODIGOPARTICULAR, c.RAZONSOCIAL, c.NOMBREFANTASIA, c.CUIT, c.CONDICIONIVA, c.DIRECCION, c.LOCALIDAD,
                   p.NOMBRE, c.CP, c.TELEFONO, c.TELEFONOCELULAR, c.EMAIL, c.CODIGOLISTA, c.BONIFICACION,
                   c.CUENTACORRIENTE, c.LIMITECREDITO, c.COMENTARIOS, c.ACTIVO,
                   c.DOCUMENTO, c.INGRESOSBRUTOS, z.DESCRIPCION, t.DESCRIPCION, c.FECHAULTIMACOMPRA,
                   c.BARRIO, c.FECHANACIMIENTO, c.FECHAALTA, c.USUARIOALTA, c.FACTURABLE, m.CONTADOCTACTE, c.DESHABILITARCTACTE,
                   c.DIASVENCIDOS, c.LISTAFIJA, c.VENDEDORFIJO, c.TRANSPORTEFIJO, c.PRIORIDAD,
                   c.PEDIDOSWEB, c.CONSULTACTACTEWEB, c.MOVIMIENTOSWEB, c.CONSULTAPRECIOSWEB, c.CONSULTASTOCKWEB, c.CONSULTAADICIONALESWEB
            FROM CLIENTES c
            LEFT JOIN ZONAS z ON z.CODIGOZONA = c.CODIGOZONA
            LEFT JOIN TRANSPORTES t ON t.CODIGOTRANSPORTE = c.CODIGOTRANSPORTE
            LEFT JOIN PROVINCIAS p ON p.CODIGOPROVINCIA = c.CODIGOPROVINCIA
            LEFT JOIN MULTIPLAZOS m ON m.CODIGOMULTIPLAZO = c.CODIGOMULTIPLAZO
            """;
        var clientes = new List<ClienteOrigen>();
        await using (var comando = new FbCommand(sqlClientes, conexion, transaccion))
        await using (var lector = await comando.ExecuteReaderAsync(ct))
        {
            while (await lector.ReadAsync(ct))
            {
                var lista = (int)(Numero(lector, 12) ?? 1);
                var web = new[] { PermisosWeb.NotasPedido, PermisosWeb.SaldoCuenta, PermisosWeb.MovimientosCuenta, PermisosWeb.Precios, PermisosWeb.Stock, PermisosWeb.Adicionales }
                    .Where((_, n) => Si(35 + n)).Aggregate(PermisosWeb.Ninguno, (juntos, p) => juntos | p);
                bool Si(int columna, bool vacio = false) => Numero(lector, columna) is { } n ? n != 0 : vacio;
                DateOnly? Fecha(int columna) => lector.IsDBNull(columna) ? null : DateOnly.FromDateTime(lector.GetDateTime(columna));
                clientes.Add(new ClienteOrigen(
                    Texto(lector, 0) ?? "",
                    Texto(lector, 1) ?? "",
                    Texto(lector, 2),
                    Texto(lector, 3),
                    Condicion(Texto(lector, 4)),
                    Texto(lector, 5),
                    Texto(lector, 6),
                    Texto(lector, 7),
                    Texto(lector, 8),
                    Texto(lector, 9),
                    Texto(lector, 11),
                    lista switch { 1 => ListaPrecio.Publico, 2 => ListaPrecio.Mecanicos, _ => ListaPrecio.Mayorista },
                    Numero(lector, 13) ?? 0,
                    0,
                    (Numero(lector, 14) ?? 0) != 0,
                    Numero(lector, 15),
                    Texto(lector, 16),
                    (Numero(lector, 17) ?? 1) != 0,
                    Texto(lector, 18),
                    Texto(lector, 19),
                    Texto(lector, 20),
                    Texto(lector, 21),
                    Fecha(22),
                    Texto(lector, 23),
                    Fecha(24),
                    Fecha(25),
                    Texto(lector, 26),
                    Si(27, vacio: true),
                    Si(28, vacio: true) ? CondicionVenta.CuentaCorriente : CondicionVenta.Contado,
                    Si(29),
                    (int?)Numero(lector, 30),
                    Si(31),
                    Si(32),
                    Si(33),
                    (int?)Numero(lector, 34),
                    web,
                    Texto(lector, 10)));
            }
        }

        const string sqlProveedores = """
            SELECT p.CODIGOPARTICULAR, p.RAZONSOCIAL, p.NOMBREFANTASIA, p.CUIT, p.CONDICIONIVA, p.INGRESOSBRUTOS, p.DIRECCION, p.LOCALIDAD,
                   v.NOMBRE, p.CP, p.TELEFONO, p.EMAIL, p.CUENTACORRIENTE, p.DIASVENCIMIENTO, p.LIMITECREDITO, p.BONIFICACION, p.COMENTARIOS, p.ACTIVO
            FROM PROVEEDORES p
            LEFT JOIN PROVINCIAS v ON v.CODIGOPROVINCIA = p.CODIGOPROVINCIA
            """;
        var proveedores = new List<ProveedorOrigen>();
        await using (var comando = new FbCommand(sqlProveedores, conexion, transaccion))
        await using (var lector = await comando.ExecuteReaderAsync(ct))
        {
            while (await lector.ReadAsync(ct))
            {
                proveedores.Add(new ProveedorOrigen(
                    Texto(lector, 0) ?? "",
                    Texto(lector, 1) ?? "",
                    Texto(lector, 2),
                    Texto(lector, 3),
                    Condicion(Texto(lector, 4)),
                    Texto(lector, 5),
                    Texto(lector, 6),
                    Texto(lector, 7),
                    Texto(lector, 8),
                    Texto(lector, 9),
                    Texto(lector, 10),
                    Texto(lector, 11),
                    (Numero(lector, 12) ?? 0) != 0,
                    (int?)Numero(lector, 13),
                    Numero(lector, 14),
                    Numero(lector, 15) ?? 0,
                    Texto(lector, 16),
                    (Numero(lector, 17) ?? 1) != 0));
            }
        }

        return new DatosOrigen(articulos, cotizacion, clientes, proveedores, await ProveedoresDeArticulosAsync(conexion, transaccion, ct));
    }

    /// <summary>
    /// Los proveedores vigentes de cada artículo (ARTICULOSPROVEEDOR) más los que figuran en alguna factura de compra, con la
    /// fecha de la última. Las compras usan los códigos internos: acá se pasan a los visibles.
    /// </summary>
    private async Task<List<ArticuloProveedorOrigen>> ProveedoresDeArticulosAsync(FbConnection conexion, FbTransaction transaccion, CancellationToken ct)
    {
        var articulos = await CodigosAsync("SELECT CODIGOARTICULO, CODIGOPARTICULAR FROM ARTICULOS");
        var proveedores = await CodigosAsync("SELECT CODIGOPROVEEDOR, CODIGOPARTICULAR FROM PROVEEDORES");

        var ingresos = new Dictionary<(string Articulo, string Proveedor), DateOnly>();
        await SumarComprasAsync(conexion, transaccion, ingresos, ct);
        if (cadenaCompras is not null)
        {
            await using var otra = new FbConnection(cadenaCompras);
            await otra.OpenAsync(ct);
            await using var lectura = await otra.BeginTransactionAsync(
                new FbTransactionOptions { TransactionBehavior = FbTransactionBehavior.Read | FbTransactionBehavior.Concurrency }, ct);
            await SumarComprasAsync(otra, lectura, ingresos, ct);
        }

        var vinculos = new Dictionary<(string Articulo, string Proveedor), (string? Codigo, decimal Precio, bool EnDolares, DateOnly? Vigencia)>();
        await using (var comando = new FbCommand(
            """
            SELECT p.CODIGOARTICULO, p.CODIGOPROVEEDOR, p.CODIGOPARTICULARPROVEEDOR, p.PRECIO, a.CODIGOMONEDA, p.FECHAVIGENCIA
            FROM ARTICULOSPROVEEDOR p JOIN ARTICULOS a ON a.CODIGOARTICULO = p.CODIGOARTICULO
            WHERE p.ACTIVO <> 0 ORDER BY p.FECHAVIGENCIA
            """, conexion, transaccion))
        await using (var lector = await comando.ExecuteReaderAsync(ct))
        {
            while (await lector.ReadAsync(ct))
            {
                var clave = (Texto(lector, 0) ?? "", Texto(lector, 1) ?? "");
                var codigo = Texto(lector, 2) is { Length: > 0 } c ? c : vinculos.GetValueOrDefault(clave).Codigo;

                // El precio está en la moneda del artículo.
                vinculos[clave] = (codigo, lector.IsDBNull(3) ? 0 : Convert.ToDecimal(lector.GetValue(3), CultureInfo.InvariantCulture), string.Equals(Texto(lector, 4), "DOLARES", StringComparison.OrdinalIgnoreCase),
                    lector.IsDBNull(5) ? null : DateOnly.FromDateTime(lector.GetDateTime(5)));
            }
        }

        return vinculos.Keys.Union(ingresos.Keys)
            .Where(c => articulos.ContainsKey(c.Articulo) && proveedores.ContainsKey(c.Proveedor))
            .Select(c =>
            {
                var v = vinculos.GetValueOrDefault(c);
                return new ArticuloProveedorOrigen(articulos[c.Articulo], proveedores[c.Proveedor], v.Codigo, ingresos.TryGetValue(c, out var fecha) ? fecha : null,
                    v.Precio > 0 ? v.Precio : null, v.EnDolares, v.Vigencia);
            })
            .ToList();

        async Task<Dictionary<string, string>> CodigosAsync(string sql)
        {
            var codigos = new Dictionary<string, string>();
            await using var comando = new FbCommand(sql, conexion, transaccion);
            await using var lector = await comando.ExecuteReaderAsync(ct);
            while (await lector.ReadAsync(ct))
            {
                codigos[Texto(lector, 0) ?? ""] = Texto(lector, 1) ?? "";
            }

            return codigos;
        }
    }

    /// <summary>La última factura de compra (FA, FB o FC) de cada artículo a cada proveedor. La recepción sin cargar viene como 30/12/1899.</summary>
    private static async Task SumarComprasAsync(FbConnection conexion, FbTransaction transaccion, Dictionary<(string, string), DateOnly> ingresos, CancellationToken ct)
    {
        const string sql = """
            SELECT b.CODIGOARTICULO, b.CODIGOPROVEEDOR,
                   MAX(CASE WHEN c.FECHARECEPCION > '2000-01-01' THEN c.FECHARECEPCION ELSE c.FECHACOMPROBANTE END)
            FROM CUERPOCOMPRAS b
            JOIN CABEZACOMPRAS c ON c.TIPOCOMPROBANTE = b.TIPOCOMPROBANTE AND c.NUMEROCOMPROBANTE = b.NUMEROCOMPROBANTE AND c.CODIGOPROVEEDOR = b.CODIGOPROVEEDOR
            WHERE b.TIPOCOMPROBANTE IN ('FA', 'FB', 'FC') AND COALESCE(c.ANULADA, 0) = 0
            GROUP BY b.CODIGOARTICULO, b.CODIGOPROVEEDOR
            """;
        await using var comando = new FbCommand(sql, conexion, transaccion);
        await using var lector = await comando.ExecuteReaderAsync(ct);
        while (await lector.ReadAsync(ct))
        {
            if (lector.IsDBNull(2))
            {
                continue;
            }

            var clave = (Texto(lector, 0) ?? "", Texto(lector, 1) ?? "");
            var fecha = DateOnly.FromDateTime(lector.GetDateTime(2));
            if (!ingresos.TryGetValue(clave, out var anterior) || fecha > anterior)
            {
                ingresos[clave] = fecha;
            }
        }
    }

    private static CondicionIva Condicion(string? codigo) => codigo?.ToUpperInvariant() switch
    {
        "RI" => CondicionIva.ResponsableInscripto,
        "MO" => CondicionIva.Monotributo,
        "EX" => CondicionIva.Exento,
        _ => CondicionIva.ConsumidorFinal,
    };

    /// <summary>Los bancos y sus sucursales, con el número que llevan en el cheque, y las cuentas propias activas.</summary>
    public async Task<BancosOrigen> LeerBancosAsync(CancellationToken ct = default)
    {
        await using var conexion = new FbConnection(cadenaConexion);
        await conexion.OpenAsync(ct);
        var bancos = await FilasAsync(conexion, "SELECT CODIGOBANCO, NOMBREBANCO FROM BANCOS ORDER BY CODIGOBANCO", l => new BancoOrigen(Texto(l, 0) ?? "", Texto(l, 1) ?? ""), ct);
        var sucursales = await FilasAsync(conexion, "SELECT CODIGOBANCO, CODIGOSUCURSALBANCO, NOMBRESUCURSAL, DIRECCION, TELEFONO FROM SUCURSALESBANCOS ORDER BY CODIGOBANCO, CODIGOSUCURSALBANCO",
            l => new SucursalOrigen(Texto(l, 0) ?? "", Texto(l, 1) ?? "", Texto(l, 2) ?? "", Texto(l, 3), Texto(l, 4)), ct);
        var cuentas = await FilasAsync(conexion, "SELECT CODIGOBANCO, CODIGOSUCURSALBANCO, NUMEROCUENTA, DENOMINACION, NUMEROCBU, CODIGOMONEDA, CHEQUERA FROM CUENTASBANCOS WHERE ACTIVO = 1 ORDER BY CODIGOBANCO, NUMEROCUENTA",
            l => new CuentaOrigen(Texto(l, 0) ?? "", Texto(l, 1), Texto(l, 2) ?? "", Texto(l, 3), Texto(l, 4), Texto(l, 5) == "DOLARES", !l.IsDBNull(6) && Convert.ToInt32(l.GetValue(6)) == 1), ct);
        return new BancosOrigen(bancos, sucursales, cuentas);
    }

    /// <summary>
    /// Lo que quedó sin saldar en las cuentas corrientes y los cheques en cartera, de las dos bases. Pendiente es lo mismo que muestra Flexxus en su
    /// vista de deuda (VISTADEUDACLIENTES): total más IVA menos lo pagado, de lo que va a cuenta corriente y no está anulado, sin remitos ni
    /// anulaciones. La segunda base es la de los presupuestos: no tiene clientes ni proveedores propios, usa los códigos internos de la principal.
    /// </summary>
    public async Task<IReadOnlyList<SaldosOrigen>> LeerSaldosAsync(CancellationToken ct = default)
    {
        await using var principal = new FbConnection(cadenaConexion);
        await principal.OpenAsync(ct);
        var clientes = await CodigosAsync(principal, "SELECT CODIGOCLIENTE, CODIGOPARTICULAR FROM CLIENTES", ct);
        var proveedores = await CodigosAsync(principal, "SELECT CODIGOPROVEEDOR, CODIGOPARTICULAR FROM PROVEEDORES", ct);
        var bancos = await CodigosAsync(principal, "SELECT CODIGOBANCO, NOMBREBANCO FROM BANCOS", ct);
        var sucursales = new Dictionary<(string, string), string>();
        foreach (var (banco, codigo, nombre) in await FilasAsync(principal, "SELECT CODIGOBANCO, CODIGOSUCURSALBANCO, NOMBRESUCURSAL FROM SUCURSALESBANCOS",
            l => (Texto(l, 0) ?? "", Texto(l, 1) ?? "", Texto(l, 2) ?? ""), ct))
        {
            sucursales[(banco, codigo)] = nombre;
        }

        var saldos = new List<SaldosOrigen> { await LeerAsync(principal, Circuito.Blanco) };
        if (cadenaCompras is not null)
        {
            await using var otra = new FbConnection(cadenaCompras);
            await otra.OpenAsync(ct);
            saldos.Add(await LeerAsync(otra, Circuito.Negro));
        }

        return saldos;

        async Task<SaldosOrigen> LeerAsync(FbConnection conexion, Circuito circuito)
        {
            List<PartidaOrigen> partidas =
            [
                .. await PartidasAsync("CABEZACOMPROBANTES", "CODIGOCLIENTE", clientes, deProveedor: false),
                .. await PartidasAsync("CABEZACOMPRAS", "CODIGOPROVEEDOR", proveedores, deProveedor: true),
            ];
            var cheques = await FilasAsync(conexion, """
                SELECT c.CODIGOCHEQUE, c.NUMEROCHEQUE, c.MONTO, c.FECHACHEQUE, c.FECHACLEARING, c.CODIGOCLIENTE, c.CHEQUEPROPIO, c.CUENTA, c.CODIGOBANCO, c.CODIGOSUCURSALBANCO,
                       c.CUITCLIENTE, c.CHEQUENOALAORDEN, c.CHEQUECRUZADO, c.TITULARCUENTA, c.ELECTRONICO, c.CODIGOCHEQUEELECTRONICO, p.FECHA
                FROM CHEQUES c LEFT JOIN CABEZAPAGOS p ON p.NUMEROPAGO = c.NUMEROPAGO
                WHERE c.ENTREGADO = 0
                """, l =>
            {
                var (banco, sucursal) = (Texto(l, 8) ?? "", Texto(l, 9) ?? "");
                var fecha = Fecha(l, 3) ?? throw new InvalidOperationException("Hay un cheque en cartera sin fecha.");
                bool Si(int columna) => (Numero(l, columna) ?? 0) != 0;
                return new ChequeOrigen(Texto(l, 0) ?? "", Texto(l, 1) ?? "", Numero(l, 2) ?? 0, fecha, Fecha(l, 4), Codigo(clientes, Texto(l, 5)), Si(6), Texto(l, 7),
                    banco, bancos.GetValueOrDefault(banco), sucursal, sucursales.GetValueOrDefault((banco, sucursal)), Texto(l, 10), Si(11), Si(12), Texto(l, 13), Si(14),
                    Texto(l, 15), Fecha(l, 16));
            }, ct);
            return new SaldosOrigen(circuito, partidas, cheques);

            Task<List<PartidaOrigen>> PartidasAsync(string tabla, string titular, Dictionary<string, string> codigos, bool deProveedor) => FilasAsync(conexion, $"""
                SELECT TIPOCOMPROBANTE, NUMEROCOMPROBANTE, {titular}, FECHACOMPROBANTE, FECHAVENCIMIENTO, TOTAL + IVA1 + IVA2 - PAGADO
                FROM {tabla}
                WHERE CUENTACORRIENTE = 1 AND ANULADA = 0 AND TIPOCOMPROBANTE NOT IN ('RE', 'RI', 'INA', 'EGA') AND ABS(TOTAL + IVA1 + IVA2 - PAGADO) >= 0.01
                """, l => new PartidaOrigen(deProveedor, Codigo(codigos, Texto(l, 2)), Texto(l, 0) ?? "", (long)(Numero(l, 1) ?? 0),
                    Fecha(l, 3) ?? throw new InvalidOperationException($"Hay un comprobante sin fecha en {tabla}."), Fecha(l, 4), Numero(l, 5) ?? 0), ct);
        }

        // Sin ficha queda el código interno entre signos, para que se note en el aviso.
        static string Codigo(Dictionary<string, string> codigos, string? interno) => codigos.GetValueOrDefault(interno ?? "") ?? $"¿{interno}?";

        // Las fechas vacías de Flexxus son el 30/12/1899.
        static DateOnly? Fecha(FbDataReader l, int columna) => l.IsDBNull(columna) || l.GetDateTime(columna).Year < 1950 ? null : DateOnly.FromDateTime(l.GetDateTime(columna));
    }

    private static async Task<Dictionary<string, string>> CodigosAsync(FbConnection conexion, string sql, CancellationToken ct)
    {
        var codigos = new Dictionary<string, string>();
        foreach (var (interno, visible) in await FilasAsync(conexion, sql, l => (Texto(l, 0) ?? "", Texto(l, 1) ?? ""), ct))
        {
            codigos[interno] = visible;
        }

        return codigos;
    }

    private static async Task<List<T>> FilasAsync<T>(FbConnection conexion, string sql, Func<FbDataReader, T> leer, CancellationToken ct)
    {
        await using var comando = new FbCommand(sql, conexion);
        await using var lector = await comando.ExecuteReaderAsync(ct);
        var filas = new List<T>();
        while (await lector.ReadAsync(ct))
        {
            filas.Add(leer(lector));
        }

        return filas;
    }

    /// <summary>Qué archivo de foto tiene enlazado cada artículo.</summary>
    public async Task<IReadOnlyList<FotoOrigen>> LeerFotosAsync(CancellationToken ct = default)
    {
        await using var conexion = new FbConnection(cadenaConexion);
        await conexion.OpenAsync(ct);
        await using var comando = new FbCommand("SELECT CODIGOPARTICULAR, FOTO FROM ARTICULOS WHERE FOTO IS NOT NULL AND FOTO <> ''", conexion);
        await using var lector = await comando.ExecuteReaderAsync(ct);
        var fotos = new List<FotoOrigen>();
        while (await lector.ReadAsync(ct))
        {
            if (Texto(lector, 0) is { Length: > 0 } codigo && Texto(lector, 1) is { Length: > 0 } ruta)
            {
                fotos.Add(new FotoOrigen(codigo, ruta));
            }
        }

        return fotos;
    }

    private static string? Texto(FbDataReader lector, int i) => lector.IsDBNull(i) ? null : Convert.ToString(lector.GetValue(i), CultureInfo.InvariantCulture)?.Trim();

    private static decimal? Numero(FbDataReader lector, int i) =>
        lector.IsDBNull(i) ? null : Convert.ToDecimal(lector.GetValue(i), CultureInfo.InvariantCulture);
}
