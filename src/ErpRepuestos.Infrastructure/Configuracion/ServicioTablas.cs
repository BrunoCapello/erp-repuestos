using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Domain.Configuracion;
using ErpRepuestos.Domain.Tesoreria;
using ErpRepuestos.Infrastructure.Comun;
using ErpRepuestos.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace ErpRepuestos.Infrastructure.Configuracion;

/// <summary>Tablas auxiliares: clases de comprobante, cuentas contables, transportes y campos dinámicos.</summary>
public sealed class ServicioTablas(ErpDbContext contexto)
{
    public async Task<IReadOnlyList<ItemTablaDto>> ListarAsync(TipoTabla tipo, bool inactivos, CancellationToken ct = default) =>
        await contexto.TablasAuxiliares.AsNoTracking()
            .Where(t => t.Tipo == tipo && (inactivos || t.Activo))
            .OrderBy(t => t.Nombre)
            .Select(t => new ItemTablaDto(t.Id, t.Tipo.ToString(), t.Codigo, t.Nombre, t.PorDefecto, t.Activo))
            .ToListAsync(ct);

    public async Task<Resultado<ItemTablaDto>> CrearAsync(TipoTabla tipo, GuardarItemTablaDto datos, CancellationToken ct = default)
    {
        var nuevo = new ItemTabla { Tipo = tipo, Nombre = "" };
        if (await AplicarAsync(nuevo, datos, ct) is { } error)
        {
            return error;
        }

        contexto.TablasAuxiliares.Add(nuevo);
        await contexto.SaveChangesAsync(ct);
        return Ok(nuevo);
    }

    public async Task<Resultado<ItemTablaDto>> EditarAsync(TipoTabla tipo, Guid id, GuardarItemTablaDto datos, CancellationToken ct = default)
    {
        var item = await contexto.TablasAuxiliares.FirstOrDefaultAsync(t => t.Id == id && t.Tipo == tipo, ct);
        if (item is null)
        {
            return Resultado<ItemTablaDto>.NoEncontrado();
        }

        if (await AplicarAsync(item, datos, ct) is { } error)
        {
            return error;
        }

        await contexto.SaveChangesAsync(ct);
        return Ok(item);
    }

    public async Task<Resultado<ItemTablaDto>> CambiarActivoAsync(TipoTabla tipo, Guid id, bool activo, CancellationToken ct = default)
    {
        var item = await contexto.TablasAuxiliares.FirstOrDefaultAsync(t => t.Id == id && t.Tipo == tipo, ct);
        if (item is null)
        {
            return Resultado<ItemTablaDto>.NoEncontrado();
        }

        if (activo)
        {
            item.Reactivar();
        }
        else
        {
            item.DarDeBaja();
            item.PorDefecto = false;
        }

        await contexto.SaveChangesAsync(ct);
        return Ok(item);
    }

    private async Task<Resultado<ItemTablaDto>?> AplicarAsync(ItemTabla item, GuardarItemTablaDto datos, CancellationToken ct)
    {
        var nombre = datos.Nombre?.Trim() ?? "";
        var codigo = string.IsNullOrWhiteSpace(datos.Codigo) ? null : datos.Codigo.Trim();
        if (nombre.Length is < 1 or > ItemTabla.LargoNombre)
        {
            return Resultado<ItemTablaDto>.Invalido("nombre", "El nombre es obligatorio (hasta 100 caracteres).");
        }

        if (codigo?.Length > 20)
        {
            return Resultado<ItemTablaDto>.Invalido("codigo", "El código admite hasta 20 caracteres.");
        }

        // El de un banco es el que va impreso en el cheque: no se inventa.
        if (item.Tipo == TipoTabla.Banco && codigo is not null && (codigo = NumeroCheque.Codigo(codigo)) is null)
        {
            return Resultado<ItemTablaDto>.Invalido("codigo", "El número de un banco tiene hasta 3 cifras. Si no lo sabés, dejalo vacío.");
        }

        var minusculas = nombre.ToLower();
        if (await contexto.TablasAuxiliares.AnyAsync(t => t.Tipo == item.Tipo && t.Id != item.Id && t.Nombre.ToLower() == minusculas, ct))
        {
            return Resultado<ItemTablaDto>.Invalido("nombre", $"Ya existe \"{nombre}\".");
        }

        var usados = await contexto.TablasAuxiliares.Where(t => t.Tipo == item.Tipo && t.Id != item.Id).Select(t => new { t.Codigo, t.Nombre }).ToListAsync(ct);
        if (codigo is not null && usados.FirstOrDefault(u => string.Equals(u.Codigo, codigo, StringComparison.OrdinalIgnoreCase)) is { } otro)
        {
            return Resultado<ItemTablaDto>.Invalido("codigo", $"El código {codigo} ya es de \"{otro.Nombre}\".");
        }

        if (datos.PorDefecto)
        {
            if (!item.Activo)
            {
                return Resultado<ItemTablaDto>.Invalido("porDefecto", "Una opción dada de baja no puede ser la de por defecto.");
            }

            foreach (var otra in await contexto.TablasAuxiliares.Where(t => t.Tipo == item.Tipo && t.PorDefecto && t.Id != item.Id).ToListAsync(ct))
            {
                otra.PorDefecto = false;
            }
        }

        item.Nombre = nombre;
        item.Codigo = item.Tipo == TipoTabla.Banco ? codigo : codigo ?? item.Codigo ?? ItemTabla.CodigosLibres(usados.Select(u => u.Codigo)).First();
        item.PorDefecto = datos.PorDefecto;
        return null;
    }

    private static Resultado<ItemTablaDto> Ok(ItemTabla t) =>
        Resultado<ItemTablaDto>.Ok(new ItemTablaDto(t.Id, t.Tipo.ToString(), t.Codigo, t.Nombre, t.PorDefecto, t.Activo));
}
