using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Infrastructure.Comun;
using ErpRepuestos.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace ErpRepuestos.Infrastructure.Articulos;

/// <summary>
/// Sube o baja el costo de muchos artículos a la vez (por ejemplo, cuando un proveedor aumenta una marca).
/// Primero se pide la vista previa y después se aplica; al aplicar se recalcula todo, así que si alguien
/// cambió un artículo en el medio se usa su costo actual. Cada artículo queda en la auditoría con su costo anterior.
/// </summary>
public sealed class ServicioActualizacionCostos(ErpDbContext contexto)
{
    public const int TamanoMuestra = 100;

    public static IReadOnlyList<decimal> Redondeos { get; } = [0.01m, 0.1m, 1m, 10m, 100m];

    public async Task<Resultado<VistaPreviaCostosDto>> VistaPreviaAsync(ActualizacionCostosDto pedido, CancellationToken ct = default)
    {
        if (Validar(pedido) is { } error)
        {
            return Resultado<VistaPreviaCostosDto>.Invalido(error.Campo, error.Mensaje);
        }

        var articulos = await Filtrar(contexto.Articulos.AsNoTracking(), pedido).OrderBy(a => a.CodigoNumero).ThenBy(a => a.Codigo).ToListAsync(ct);
        var cambios = articulos
            .Select(a => new CambioCostoDto(a.Id, a.Codigo, a.Descripcion, a.MonedaCosto.ToString(), a.Costo,
                CostoNuevo(a.Costo, pedido.Porcentaje, pedido.RedondearA)))
            .Where(c => c.CostoNuevo != c.CostoActual)
            .ToList();
        return Resultado<VistaPreviaCostosDto>.Ok(new VistaPreviaCostosDto(cambios.Count, cambios.Take(TamanoMuestra).ToList()));
    }

    public async Task<Resultado<ResultadoActualizacionCostosDto>> AplicarAsync(ActualizacionCostosDto pedido, CancellationToken ct = default)
    {
        if (Validar(pedido) is { } error)
        {
            return Resultado<ResultadoActualizacionCostosDto>.Invalido(error.Campo, error.Mensaje);
        }

        // Todo en un solo SaveChanges: o se actualizan todos o ninguno.
        var articulos = await Filtrar(contexto.Articulos, pedido).ToListAsync(ct);
        var actualizados = 0;
        foreach (var articulo in articulos)
        {
            var nuevo = CostoNuevo(articulo.Costo, pedido.Porcentaje, pedido.RedondearA);
            if (nuevo != articulo.Costo)
            {
                articulo.Costo = nuevo;
                articulo.MarcarCambioDeCosto(DateTimeOffset.UtcNow);
                actualizados++;
            }
        }

        await contexto.SaveChangesAsync(ct);
        return Resultado<ResultadoActualizacionCostosDto>.Ok(new ResultadoActualizacionCostosDto(actualizados));
    }

    /// <summary>Aplica el porcentaje y redondea al múltiplo más cercano (los medios, hacia arriba).</summary>
    public static decimal CostoNuevo(decimal costo, decimal porcentaje, decimal redondearA)
    {
        var bruto = costo * (1 + porcentaje / 100m);
        return Math.Round(bruto / redondearA, 0, MidpointRounding.AwayFromZero) * redondearA;
    }

    private static IQueryable<Articulo> Filtrar(IQueryable<Articulo> consulta, ActualizacionCostosDto p)
    {
        consulta = consulta.Where(a => a.Activo && a.Costo > 0);
        if (p.RubroId is { } r)
        {
            consulta = consulta.Where(a => a.RubroId == r);
        }

        if (p.FamiliaId is { } f)
        {
            consulta = consulta.Where(a => a.FamiliaId == f);
        }

        if (p.MarcaId is { } m)
        {
            consulta = consulta.Where(a => a.MarcaId == m);
        }

        if (p.ProveedorId is { } proveedor)
        {
            consulta = consulta.Where(a => a.Proveedores.Any(x => x.ProveedorId == proveedor));
        }

        if (!string.IsNullOrEmpty(p.MonedaCosto))
        {
            var moneda = Enum.Parse<Moneda>(p.MonedaCosto);
            consulta = consulta.Where(a => a.MonedaCosto == moneda);
        }

        return consulta;
    }

    private static (string Campo, string Mensaje)? Validar(ActualizacionCostosDto p)
    {
        if (p.Porcentaje == 0 || p.Porcentaje <= -100 || p.Porcentaje > 1000)
        {
            return ("porcentaje", "El porcentaje tiene que ser distinto de cero, mayor a -100 % y hasta 1.000 %.");
        }

        if (!Redondeos.Contains(p.RedondearA))
        {
            return ("redondearA", "El redondeo tiene que ser 0,01, 0,1, 1, 10 o 100.");
        }

        if (!string.IsNullOrEmpty(p.MonedaCosto) && !Enum.GetNames<Moneda>().Contains(p.MonedaCosto))
        {
            return ("monedaCosto", "La moneda tiene que ser Pesos, Dolares o vacía para ambas.");
        }

        return null;
    }
}
