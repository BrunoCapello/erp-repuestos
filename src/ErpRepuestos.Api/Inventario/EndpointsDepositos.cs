using ErpRepuestos.Contratos.Inventario;
using ErpRepuestos.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace ErpRepuestos.Api.Inventario;

public static class EndpointsDepositos
{
    public static void MapearDepositos(this IEndpointRouteBuilder app)
    {
        // Cualquier usuario logueado (con la clave ya cambiada) puede ver los depósitos.
        app.MapGet("/depositos", async (ErpDbContext contexto, CancellationToken ct) =>
            await contexto.Depositos
                .Where(d => d.Activo)
                .OrderByDescending(d => d.Principal)
                .ThenBy(d => d.Nombre)
                .Select(d => new DepositoDto(d.Id, d.Nombre, d.Direccion))
                .ToListAsync(ct))
            .RequireAuthorization();
    }
}
