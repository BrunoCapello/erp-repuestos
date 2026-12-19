using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Domain.Comun;
using ErpRepuestos.Infrastructure.Comun;
using ErpRepuestos.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace ErpRepuestos.Infrastructure.Articulos;

/// <summary>
/// Alta, renombre y baja de rubros, familias y marcas. El nombre no se repite (sin importar mayúsculas).
/// Los cambios quedan en la auditoría por el interceptor.
/// </summary>
public sealed class ServicioClasificaciones<T>(ErpDbContext contexto) where T : Entidad, IClasificacion
{
    public async Task<IReadOnlyList<ClasificacionDto>> ListarAsync(bool incluirInactivos, CancellationToken ct = default) =>
        await contexto.Set<T>()
            .Where(c => incluirInactivos || c.Activo)
            .OrderBy(c => c.Nombre)
            .Select(c => new ClasificacionDto(c.Id, c.Nombre, c.Activo))
            .ToListAsync(ct);

    public async Task<Resultado<ClasificacionDto>> CrearAsync(GuardarClasificacionDto datos, Func<string, T> crear)
    {
        var (nombre, error) = await ValidarAsync(datos.Nombre, null);
        if (error is not null)
        {
            return error;
        }

        var nueva = crear(nombre);
        contexto.Set<T>().Add(nueva);
        await contexto.SaveChangesAsync();
        return Resultado<ClasificacionDto>.Ok(ADto(nueva));
    }

    public async Task<Resultado<ClasificacionDto>> RenombrarAsync(Guid id, GuardarClasificacionDto datos)
    {
        var existente = await contexto.Set<T>().FindAsync(id);
        if (existente is null)
        {
            return Resultado<ClasificacionDto>.NoEncontrado();
        }

        var (nombre, error) = await ValidarAsync(datos.Nombre, id);
        if (error is not null)
        {
            return error;
        }

        existente.Nombre = nombre;
        await contexto.SaveChangesAsync();
        return Resultado<ClasificacionDto>.Ok(ADto(existente));
    }

    public async Task<Resultado<ClasificacionDto>> CambiarActivoAsync(Guid id, bool activo)
    {
        var existente = await contexto.Set<T>().FindAsync(id);
        if (existente is null)
        {
            return Resultado<ClasificacionDto>.NoEncontrado();
        }

        if (activo)
        {
            existente.Reactivar();
        }
        else
        {
            existente.DarDeBaja();
        }

        await contexto.SaveChangesAsync();
        return Resultado<ClasificacionDto>.Ok(ADto(existente));
    }

    private async Task<(string Nombre, Resultado<ClasificacionDto>? Error)> ValidarAsync(string? nombre, Guid? id)
    {
        var limpio = nombre?.Trim() ?? "";
        if (limpio.Length is < 1 or > 100)
        {
            return (limpio, Resultado<ClasificacionDto>.Invalido("nombre", "El nombre es obligatorio (hasta 100 caracteres)."));
        }

        var minusculas = limpio.ToLower();
        if (await contexto.Set<T>().AnyAsync(c => c.Id != id && c.Nombre.ToLower() == minusculas))
        {
            return (limpio, Resultado<ClasificacionDto>.Invalido("nombre", $"Ya existe \"{limpio}\"."));
        }

        return (limpio, null);
    }

    private static ClasificacionDto ADto(T c) => new(c.Id, c.Nombre, c.Activo);
}
