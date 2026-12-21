using System.Globalization;
using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Infrastructure.Migracion;
using FirebirdSql.Data.FirebirdClient;

namespace ErpRepuestos.Importador;

/// <summary>
/// Lee la base de Flexxus (Firebird). Solo lee: no cambia nada en el origen.
/// El código visible del artículo es CODIGOPARTICULAR; CODIGOARTICULO es interno de Flexxus.
/// Listas de Flexxus: 1 = público y 3 = mayorista (MARGEN1 y MARGEN3). La 2 (mecánicos) y la 4 no se migran como listas.
/// La ubicación es el subdepósito del artículo (SUBDEPOSITOS, ej. "10D").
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
                   sd.DESCRIPCIONSUBDEPOSITO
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
                    Texto(lector, 12)));
            }
        }

        decimal? cotizacion;
        await using (var comando = new FbCommand("SELECT CAMBIO FROM MONEDAS WHERE CODIGOMONEDA = 'DOLARES'", conexion, transaccion))
        {
            cotizacion = await comando.ExecuteScalarAsync(ct) is { } v and not DBNull ? Convert.ToDecimal(v, CultureInfo.InvariantCulture) : null;
        }

        return new DatosOrigen(articulos, cotizacion);
    }

    private static string? Texto(FbDataReader lector, int i) => lector.IsDBNull(i) ? null : Convert.ToString(lector.GetValue(i), CultureInfo.InvariantCulture)?.Trim();

    private static decimal? Numero(FbDataReader lector, int i) =>
        lector.IsDBNull(i) ? null : Convert.ToDecimal(lector.GetValue(i), CultureInfo.InvariantCulture);
}
