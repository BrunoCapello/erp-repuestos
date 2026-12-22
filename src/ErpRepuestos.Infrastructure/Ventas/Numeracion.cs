using ErpRepuestos.Domain.Ventas;
using ErpRepuestos.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace ErpRepuestos.Infrastructure.Ventas;

/// <summary>Punto de venta y numeración de todo lo que emite la empresa.</summary>
internal static class Numeracion
{
    public const string Recibo = "Recibo";
    public const string OrdenPago = "OrdenPago";

    /// <summary>El cargado en Configuración; si no hay, el de appsettings.</summary>
    public static async Task<int> PuntoVentaAsync(this ErpDbContext contexto, OpcionesVentas opciones, Circuito circuito, CancellationToken ct) =>
        await contexto.PuntosVenta.AsNoTracking().Where(p => p.Circuito == circuito).Select(p => (int?)p.Numero).FirstOrDefaultAsync(ct)
        ?? opciones.PuntoVenta(circuito);

    /// <summary>El próximo número. Hay que llamarlo dentro de una transacción y guardar después.</summary>
    public static async Task<long> TomarNumeroAsync(this ErpDbContext contexto, Circuito circuito, string tipo, string letra, int puntoVenta, CancellationToken ct)
    {
        var numerador = await contexto.BloquearNumeradorAsync(circuito, tipo, letra, puntoVenta, ct);
        numerador.Ultimo++;
        return numerador.Ultimo;
    }

    /// <summary>La fila queda bloqueada hasta el final de la transacción: dos comprobantes a la vez nunca toman el mismo número.</summary>
    public static async Task<Numerador> BloquearNumeradorAsync(this ErpDbContext contexto, Circuito circuito, string tipo, string letra, int puntoVenta, CancellationToken ct)
    {
        var texto = circuito.ToString();
        var emitido = await contexto.UltimoEmitidoAsync(circuito, tipo, letra, puntoVenta, ct);
        await contexto.Database.ExecuteSqlInterpolatedAsync(
            $"INSERT INTO numeradores (circuito, tipo, letra, punto_venta, ultimo) VALUES ({texto}, {tipo}, {letra}, {puntoVenta}, {emitido}) ON CONFLICT DO NOTHING", ct);
        return await contexto.Numeradores
            .FromSqlInterpolated($"SELECT * FROM numeradores WHERE circuito = {texto} AND tipo = {tipo} AND letra = {letra} AND punto_venta = {puntoVenta} FOR UPDATE")
            .SingleAsync(ct);
    }

    /// <summary>El número más alto ya usado, o cero.</summary>
    public static async Task<long> UltimoEmitidoAsync(this ErpDbContext contexto, Circuito circuito, string tipo, string letra, int puntoVenta, CancellationToken ct) => tipo switch
    {
        Recibo => await contexto.Recibos.Where(r => r.Circuito == circuito && r.PuntoVenta == puntoVenta).MaxAsync(r => (long?)r.Numero, ct),
        OrdenPago => await contexto.PagosProveedor.Where(p => p.Circuito == circuito && p.PuntoVenta == puntoVenta).MaxAsync(p => (long?)p.Numero, ct),
        _ => await MaximoAsync(contexto.Comprobantes, circuito, Enum.Parse<TipoComprobante>(tipo), letra, puntoVenta, ct),
    } ?? 0;

    private static Task<long?> MaximoAsync(IQueryable<Comprobante> comprobantes, Circuito circuito, TipoComprobante tipo, string letra, int puntoVenta, CancellationToken ct) =>
        comprobantes.Where(c => c.Circuito == circuito && c.Tipo == tipo && c.PuntoVenta == puntoVenta && (letra == "X" || c.Letra == letra)).MaxAsync(c => (long?)c.Numero, ct);
}
