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
/// <param name="cadenaCompras">La segunda base (DB-MLT), que tiene más compras y ningún maestro. Solo se usa para la fecha del último ingreso.</param>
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
        var bancos = await FilasAsync("SELECT CODIGOBANCO, NOMBREBANCO FROM BANCOS ORDER BY CODIGOBANCO", l => new BancoOrigen(Texto(l, 0) ?? "", Texto(l, 1) ?? ""));
        var sucursales = await FilasAsync("SELECT CODIGOBANCO, CODIGOSUCURSALBANCO, NOMBRESUCURSAL, DIRECCION, TELEFONO FROM SUCURSALESBANCOS ORDER BY CODIGOBANCO, CODIGOSUCURSALBANCO",
            l => new SucursalOrigen(Texto(l, 0) ?? "", Texto(l, 1) ?? "", Texto(l, 2) ?? "", Texto(l, 3), Texto(l, 4)));
        var cuentas = await FilasAsync("SELECT CODIGOBANCO, CODIGOSUCURSALBANCO, NUMEROCUENTA, DENOMINACION, NUMEROCBU, CODIGOMONEDA, CHEQUERA FROM CUENTASBANCOS WHERE ACTIVO = 1 ORDER BY CODIGOBANCO, NUMEROCUENTA",
            l => new CuentaOrigen(Texto(l, 0) ?? "", Texto(l, 1), Texto(l, 2) ?? "", Texto(l, 3), Texto(l, 4), Texto(l, 5) == "DOLARES", !l.IsDBNull(6) && Convert.ToInt32(l.GetValue(6)) == 1));
        return new BancosOrigen(bancos, sucursales, cuentas);

        async Task<List<T>> FilasAsync<T>(string sql, Func<FbDataReader, T> leer)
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
