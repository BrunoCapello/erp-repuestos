using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Infrastructure.Auditoria;
using ErpRepuestos.Infrastructure.Comun;
using ErpRepuestos.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace ErpRepuestos.Infrastructure.Articulos;

/// <summary>Cotización del dólar comprador: la carga el administrador a mano y queda el historial.</summary>
public sealed class ServicioCotizacion(ErpDbContext contexto, IUsuarioActual usuarioActual, TimeProvider reloj)
{
    public async Task<CotizacionDto?> VigenteAsync(CancellationToken ct = default) =>
        await contexto.CotizacionesDolar
            .OrderByDescending(c => c.Fecha).ThenByDescending(c => c.Id)
            .Select(c => new CotizacionDto(c.Valor, c.Fecha, c.Usuario))
            .FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<CotizacionDto>> HistorialAsync(int cantidad = 50, CancellationToken ct = default) =>
        await contexto.CotizacionesDolar
            .OrderByDescending(c => c.Fecha).ThenByDescending(c => c.Id)
            .Take(Math.Clamp(cantidad, 1, 500))
            .Select(c => new CotizacionDto(c.Valor, c.Fecha, c.Usuario))
            .ToListAsync(ct);

    public async Task<Resultado<CotizacionDto>> RegistrarAsync(decimal valor)
    {
        if (valor <= 0 || valor > 1_000_000)
        {
            return Resultado<CotizacionDto>.Invalido("valor", "La cotización tiene que ser mayor a cero.");
        }

        var cotizacion = new CotizacionDolar
        {
            Fecha = reloj.GetUtcNow(),
            Valor = Math.Round(valor, 4),
            Usuario = usuarioActual.Nombre,
        };
        contexto.CotizacionesDolar.Add(cotizacion);
        await contexto.SaveChangesAsync();
        return Resultado<CotizacionDto>.Ok(new CotizacionDto(cotizacion.Valor, cotizacion.Fecha, cotizacion.Usuario));
    }
}
