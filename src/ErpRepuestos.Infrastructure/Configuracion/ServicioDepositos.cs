using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Domain.Inventario;
using ErpRepuestos.Infrastructure.Comun;
using ErpRepuestos.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace ErpRepuestos.Infrastructure.Configuracion;

/// <summary>Alta, cambios y baja de los depósitos.</summary>
public sealed class ServicioDepositos(ErpDbContext contexto)
{
    public async Task<IReadOnlyList<DepositoFichaDto>> ListarAsync(CancellationToken ct = default) =>
        await contexto.Depositos.AsNoTracking()
            .OrderByDescending(d => d.Activo).ThenByDescending(d => d.Principal).ThenBy(d => d.Nombre)
            .Select(d => new DepositoFichaDto(d.Id, d.Nombre, d.Direccion, d.Principal, d.Activo,
                contexto.Stock.Where(s => s.DepositoId == d.Id).Sum(s => (decimal?)s.Cantidad) ?? 0))
            .ToListAsync(ct);

    /// <param name="id">null: uno nuevo.</param>
    public async Task<Resultado<DepositoFichaDto>> GuardarAsync(Guid? id, GuardarDepositoDto datos, CancellationToken ct = default)
    {
        var nombre = datos.Nombre?.Trim() ?? "";
        var direccion = string.IsNullOrWhiteSpace(datos.Direccion) ? null : datos.Direccion.Trim();
        if (nombre.Length is 0 or > 100)
        {
            return Resultado<DepositoFichaDto>.Invalido("nombre", "El nombre es obligatorio y admite hasta 100 letras.");
        }

        if (direccion?.Length > 200)
        {
            return Resultado<DepositoFichaDto>.Invalido("direccion", "La dirección admite hasta 200 letras.");
        }

        await using var transaccion = await BloquearAsync(ct);
        var deposito = id is null ? new Deposito { Nombre = nombre } : await contexto.Depositos.FirstOrDefaultAsync(d => d.Id == id, ct);
        if (deposito is null)
        {
            return Resultado<DepositoFichaDto>.NoEncontrado();
        }

        if (await contexto.Depositos.AnyAsync(d => d.Id != deposito.Id && d.Nombre.ToLower() == nombre.ToLower(), ct))
        {
            return Resultado<DepositoFichaDto>.Invalido("nombre", "Ya hay un depósito con ese nombre.");
        }

        if (deposito.Principal && !datos.Principal)
        {
            return Resultado<DepositoFichaDto>.Invalido("principal", "Tiene que haber un depósito principal: marcá otro como principal y este deja de serlo.");
        }

        if (datos.Principal && !deposito.Activo)
        {
            return Resultado<DepositoFichaDto>.Invalido("principal", "Un depósito dado de baja no puede ser el principal.");
        }

        if (id is null)
        {
            contexto.Depositos.Add(deposito);
        }

        if (datos.Principal && !deposito.Principal)
        {
            foreach (var otro in await contexto.Depositos.Where(d => d.Principal).ToListAsync(ct))
            {
                otro.Principal = false;
            }
        }

        deposito.Nombre = nombre;
        deposito.Direccion = direccion;
        deposito.Principal = datos.Principal;
        await contexto.SaveChangesAsync(ct);
        await transaccion.CommitAsync(ct);
        return await FichaAsync(deposito.Id, ct);
    }

    public async Task<Resultado<DepositoFichaDto>> CambiarActivoAsync(Guid id, bool activo, CancellationToken ct = default)
    {
        await using var transaccion = await BloquearAsync(ct);
        var deposito = await contexto.Depositos.FirstOrDefaultAsync(d => d.Id == id, ct);
        if (deposito is null)
        {
            return Resultado<DepositoFichaDto>.NoEncontrado();
        }

        if (activo)
        {
            deposito.Reactivar();
        }
        else if (deposito.Principal)
        {
            return Resultado<DepositoFichaDto>.Invalido("principal", "Es el depósito principal: marcá otro como principal antes de darlo de baja.");
        }
        else if (await contexto.Stock.AnyAsync(s => s.DepositoId == id && s.Cantidad != 0, ct))
        {
            return Resultado<DepositoFichaDto>.Invalido("stock", "Todavía tiene stock: pasalo a otro depósito con Ajustes de stock y después dalo de baja.");
        }
        else
        {
            deposito.DarDeBaja();
        }

        await contexto.SaveChangesAsync(ct);
        await transaccion.CommitAsync(ct);
        return await FichaAsync(id, ct);
    }

    /// <summary>De a un cambio por vez, para que nunca queden dos principales.</summary>
    private async Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction> BloquearAsync(CancellationToken ct)
    {
        var transaccion = await contexto.Database.BeginTransactionAsync(ct);
        await contexto.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(hashtext('depositos'))", ct);
        return transaccion;
    }

    private async Task<Resultado<DepositoFichaDto>> FichaAsync(Guid id, CancellationToken ct) =>
        Resultado<DepositoFichaDto>.Ok((await ListarAsync(ct)).First(d => d.Id == id));
}
