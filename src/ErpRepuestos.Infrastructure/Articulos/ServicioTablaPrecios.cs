using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Infrastructure.Comun;
using ErpRepuestos.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace ErpRepuestos.Infrastructure.Articulos;

/// <summary>
/// Tramos de costo con el porcentaje de cada lista (pública y mayorista). Los edita el usuario como una tabla:
/// se manda la tabla completa y los tramos que ya no están se dan de baja.
/// </summary>
public sealed class ServicioTablaPrecios(ErpDbContext contexto, ServicioCotizacion cotizaciones)
{
    public const int MaximoTramos = 50;

    public async Task<IReadOnlyList<TramoPrecioDto>> ListarAsync(CancellationToken ct = default) =>
        await contexto.TramosPrecio.AsNoTracking()
            .Where(t => t.Activo)
            .OrderBy(t => t.CostoDesde)
            .Select(t => new TramoPrecioDto(t.Id, t.CostoDesde, t.MargenPublico, t.MargenMayorista, t.MargenMecanicos))
            .ToListAsync(ct);

    /// <summary>La tabla vigente con la cotización del dólar, para calcular precios.</summary>
    public async Task<TablaPrecios> ObtenerAsync(CancellationToken ct = default)
    {
        var tramos = await contexto.TramosPrecio.AsNoTracking().Where(t => t.Activo).ToListAsync(ct);
        var cotizacion = (await cotizaciones.VigenteAsync(ct))?.Valor ?? 0;
        return new TablaPrecios(tramos, cotizacion);
    }

    public async Task<Resultado<IReadOnlyList<TramoPrecioDto>>> GuardarAsync(GuardarTramosDto datos, CancellationToken ct = default)
    {
        var pedidos = datos.Tramos ?? [];
        if (Validar(pedidos) is { } error)
        {
            return Resultado<IReadOnlyList<TramoPrecioDto>>.Invalido("tramos", error);
        }

        var actuales = await contexto.TramosPrecio.Where(t => t.Activo).ToListAsync(ct);
        foreach (var pedido in pedidos)
        {
            var tramo = pedido.Id is { } id ? actuales.FirstOrDefault(t => t.Id == id) : null;
            if (pedido.Id is not null && tramo is null)
            {
                return Resultado<IReadOnlyList<TramoPrecioDto>>.Invalido("tramos", "Uno de los tramos ya no existe. Actualizá la pantalla.");
            }

            if (tramo is null)
            {
                tramo = new TramoPrecio();
                contexto.TramosPrecio.Add(tramo);
            }

            // Se asigna solo lo que cambió, para que la auditoría no registre cambios que no hubo.
            if (tramo.CostoDesde != pedido.CostoDesde)
            {
                tramo.CostoDesde = pedido.CostoDesde;
            }

            if (tramo.MargenPublico != pedido.MargenPublico)
            {
                tramo.MargenPublico = pedido.MargenPublico;
            }

            if (tramo.MargenMayorista != pedido.MargenMayorista)
            {
                tramo.MargenMayorista = pedido.MargenMayorista;
            }

            if (tramo.MargenMecanicos != pedido.MargenMecanicos)
            {
                tramo.MargenMecanicos = pedido.MargenMecanicos;
            }
        }

        var quedan = pedidos.Where(p => p.Id is not null).Select(p => p.Id!.Value).ToHashSet();
        foreach (var quitado in actuales.Where(t => !quedan.Contains(t.Id)))
        {
            quitado.DarDeBaja();
        }

        await contexto.SaveChangesAsync(ct);
        return Resultado<IReadOnlyList<TramoPrecioDto>>.Ok(await ListarAsync(ct));
    }

    private static string? Validar(IReadOnlyList<TramoPrecioEditadoDto> tramos)
    {
        if (tramos.Count > MaximoTramos)
        {
            return $"Puede haber hasta {MaximoTramos} tramos.";
        }

        if (tramos.Any(t => t.CostoDesde < 0))
        {
            return "El costo desde el que rige un tramo no puede ser negativo.";
        }

        if (tramos.Any(t => t.MargenPublico is < -100 or > 10_000 || t.MargenMayorista is < -100 or > 10_000 || t.MargenMecanicos is < -100 or > 10_000))
        {
            return "Los porcentajes tienen que estar entre -100 % y 10.000 %.";
        }

        if (tramos.GroupBy(t => t.CostoDesde).FirstOrDefault(g => g.Count() > 1) is { } repetido)
        {
            return $"Hay dos tramos que empiezan en {repetido.Key:N2}.";
        }

        if (tramos.Where(t => t.Id is not null).GroupBy(t => t.Id).Any(g => g.Count() > 1))
        {
            return "Un tramo aparece dos veces.";
        }

        return null;
    }
}
