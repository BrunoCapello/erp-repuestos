using System.Text.Json;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Domain.Auditoria;
using ErpRepuestos.Domain.Configuracion;
using ErpRepuestos.Domain.Ventas;
using ErpRepuestos.Infrastructure.Auditoria;
using ErpRepuestos.Infrastructure.Comun;
using ErpRepuestos.Infrastructure.Persistencia;
using ErpRepuestos.Infrastructure.Ventas;
using Microsoft.EntityFrameworkCore;

namespace ErpRepuestos.Infrastructure.Configuracion;

/// <summary>
/// El punto de venta de cada circuito y el próximo número de cada comprobante. Sirve para seguir
/// la numeración del sistema anterior: se carga el número que sigue y desde ahí corre solo.
/// </summary>
public sealed class ServicioPuntosVenta(ErpDbContext contexto, OpcionesVentas opciones, IUsuarioActual usuario, TimeProvider reloj)
{
    private const long NumeroMaximo = 99_999_999;

    public async Task<IReadOnlyList<PuntoVentaDto>> ListarAsync(CancellationToken ct = default) =>
        [await ObtenerAsync(Circuito.Blanco, null, ct), await ObtenerAsync(Circuito.Negro, null, ct)];

    /// <param name="numero">Para ver cómo sigue la numeración en otro punto de venta antes de cambiarlo. null: el actual.</param>
    public async Task<PuntoVentaDto> ObtenerAsync(Circuito circuito, int? numero, CancellationToken ct = default)
    {
        var punto = numero ?? await contexto.PuntoVentaAsync(opciones, circuito, ct);
        var guardados = await contexto.Numeradores.AsNoTracking().Where(n => n.Circuito == circuito && n.PuntoVenta == punto).ToListAsync(ct);
        var filas = new List<NumeracionDto>();
        foreach (var (tipo, letra, nombre) in Tipos(circuito))
        {
            var emitido = await contexto.UltimoEmitidoAsync(circuito, tipo, letra, punto, ct);
            var ultimo = guardados.FirstOrDefault(n => n.Tipo == tipo && n.Letra == letra)?.Ultimo ?? emitido;
            filas.Add(new NumeracionDto(tipo, letra, nombre, emitido, ultimo + 1));
        }

        return new PuntoVentaDto(circuito.ToString(), punto, filas);
    }

    public async Task<Resultado<PuntoVentaDto>> GuardarAsync(Circuito circuito, GuardarPuntoVentaDto datos, CancellationToken ct = default)
    {
        if (datos.Numero is < 1 or > 99_999)
        {
            return Resultado<PuntoVentaDto>.Invalido("numero", "El punto de venta va del 1 al 99999.");
        }

        var otro = circuito == Circuito.Negro ? Circuito.Blanco : Circuito.Negro;
        if (await contexto.PuntoVentaAsync(opciones, otro, ct) == datos.Numero)
        {
            return Resultado<PuntoVentaDto>.Invalido("numero", "Las facturas y los presupuestos no pueden usar el mismo punto de venta.");
        }

        await using var transaccion = await contexto.Database.BeginTransactionAsync(ct);
        await contexto.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(hashtext('puntos_venta'))", ct);
        var punto = await contexto.PuntosVenta.FirstOrDefaultAsync(p => p.Circuito == circuito, ct);
        if (punto is null)
        {
            contexto.PuntosVenta.Add(punto = new PuntoVentaCircuito { Circuito = circuito });
        }

        punto.Numero = datos.Numero;
        var cambios = new Dictionary<string, object>();
        foreach (var (tipo, letra, nombre) in Tipos(circuito))
        {
            if (datos.Proximos?.FirstOrDefault(p => p.Tipo == tipo && p.Letra == letra) is not { } pedido)
            {
                continue;
            }

            if (pedido.Proximo is < 1 or > NumeroMaximo)
            {
                return Resultado<PuntoVentaDto>.Invalido("proximo", $"{nombre}: el próximo número va del 1 al {NumeroMaximo}.");
            }

            var numerador = await contexto.BloquearNumeradorAsync(circuito, tipo, letra, datos.Numero, ct);
            if (numerador.Ultimo == pedido.Proximo - 1)
            {
                continue;
            }

            // Se vuelve a mirar con la fila ya bloqueada: mientras se editaba la pantalla pudo salir otro comprobante.
            var emitido = await contexto.UltimoEmitidoAsync(circuito, tipo, letra, datos.Numero, ct);
            if (pedido.Proximo <= emitido)
            {
                return Resultado<PuntoVentaDto>.Invalido("proximo", $"{nombre}: ya se emitió el número {emitido}, el próximo tiene que ser mayor.");
            }

            cambios[$"Próximo número de {nombre}"] = new { antes = numerador.Ultimo + 1, despues = pedido.Proximo };
            numerador.Ultimo = pedido.Proximo - 1;
        }

        if (cambios.Count > 0)
        {
            contexto.Auditoria.Add(new RegistroAuditoria
            {
                Fecha = reloj.GetUtcNow(),
                Usuario = usuario.Nombre,
                Accion = AccionAuditoria.Modificacion,
                Entidad = nameof(PuntoVentaCircuito),
                EntidadId = punto.Id.ToString(),
                Cambios = JsonSerializer.Serialize(cambios),
            });
        }

        await contexto.SaveChangesAsync(ct);
        await transaccion.CommitAsync(ct);
        return Resultado<PuntoVentaDto>.Ok(await ObtenerAsync(circuito, null, ct));
    }

    private static IEnumerable<(string Tipo, string Letra, string Nombre)> Tipos(Circuito circuito)
    {
        foreach (var tipo in new[] { TipoComprobante.Factura, TipoComprobante.NotaCredito, TipoComprobante.NotaDebito })
        {
            yield return (tipo.ToString(), "A", $"{tipo.Nombre(circuito)} A");
            yield return (tipo.ToString(), "B", $"{tipo.Nombre(circuito)} B");
        }

        yield return (nameof(TipoComprobante.NotaPedido), "X", "Nota de pedido");
        if (circuito == Circuito.Blanco)
        {
            yield return (nameof(TipoComprobante.Remito), "X", "Remito");
        }

        yield return (Numeracion.Recibo, "X", "Recibo");
        yield return (Numeracion.OrdenPago, "X", "Orden de pago");
    }
}
