using System.Globalization;
using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Domain.Clientes;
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
public sealed class LectorFlexxus(string cadenaConexion)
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
                   c.DOCUMENTO, c.INGRESOSBRUTOS, z.DESCRIPCION, t.DESCRIPCION, c.FECHAULTIMACOMPRA
            FROM CLIENTES c
            LEFT JOIN ZONAS z ON z.CODIGOZONA = c.CODIGOZONA
            LEFT JOIN TRANSPORTES t ON t.CODIGOTRANSPORTE = c.CODIGOTRANSPORTE
            LEFT JOIN PROVINCIAS p ON p.CODIGOPROVINCIA = c.CODIGOPROVINCIA
            """;
        var clientes = new List<ClienteOrigen>();
        await using (var comando = new FbCommand(sqlClientes, conexion, transaccion))
        await using (var lector = await comando.ExecuteReaderAsync(ct))
        {
            while (await lector.ReadAsync(ct))
            {
                var lista = (int)(Numero(lector, 12) ?? 1);
                var telefonos = string.Join(" / ", new[] { Texto(lector, 9), Texto(lector, 10) }.Where(t => !string.IsNullOrWhiteSpace(t)));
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
                    telefonos,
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
                    lector.IsDBNull(22) ? null : DateOnly.FromDateTime(lector.GetDateTime(22))));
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

        return new DatosOrigen(articulos, cotizacion, clientes, proveedores);
    }

    private static CondicionIva Condicion(string? codigo) => codigo?.ToUpperInvariant() switch
    {
        "RI" => CondicionIva.ResponsableInscripto,
        "MO" => CondicionIva.Monotributo,
        "EX" => CondicionIva.Exento,
        _ => CondicionIva.ConsumidorFinal,
    };

    private static string? Texto(FbDataReader lector, int i) => lector.IsDBNull(i) ? null : Convert.ToString(lector.GetValue(i), CultureInfo.InvariantCulture)?.Trim();

    private static decimal? Numero(FbDataReader lector, int i) =>
        lector.IsDBNull(i) ? null : Convert.ToDecimal(lector.GetValue(i), CultureInfo.InvariantCulture);
}
