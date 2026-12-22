using System.Text.Json;
using ErpRepuestos.Domain.Auditoria;
using ErpRepuestos.Domain.Comun;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace ErpRepuestos.Infrastructure.Auditoria;

/// <summary>
/// Antes de cada guardado, completa las fechas de las entidades y agrega un registro de
/// auditoría por cada alta, modificación o baja. Todo va en la misma transacción.
/// </summary>
public sealed class AuditoriaInterceptor(IUsuarioActual usuarioActual, TimeProvider reloj) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Auditar(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Auditar(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void Auditar(DbContext? contexto)
    {
        if (contexto is null)
        {
            return;
        }

        var ahora = reloj.GetUtcNow();
        var registros = new List<RegistroAuditoria>();

        foreach (var entrada in contexto.ChangeTracker.Entries<Entidad>().ToList())
        {
            var accion = ObtenerAccion(entrada);
            if (accion is null)
            {
                continue;
            }

            if (entrada.State == EntityState.Added)
            {
                entrada.Entity.CreadoEn = ahora;
            }
            else
            {
                entrada.Entity.ModificadoEn = ahora;
            }

            registros.Add(new RegistroAuditoria
            {
                Fecha = ahora,
                Usuario = usuarioActual.Nombre,
                Accion = accion.Value,
                Entidad = entrada.Metadata.ClrType.Name,
                EntidadId = entrada.Entity.Id.ToString(),
                Cambios = SerializarCambios(entrada),
            });
        }

        contexto.Set<RegistroAuditoria>().AddRange(registros);
    }

    private static AccionAuditoria? ObtenerAccion(EntityEntry<Entidad> entrada)
    {
        switch (entrada.State)
        {
            case EntityState.Added:
                return AccionAuditoria.Alta;
            case EntityState.Deleted:
                // Las entidades no se borran físicamente: se usa DarDeBaja().
                throw new InvalidOperationException(
                    $"No se puede borrar {entrada.Metadata.ClrType.Name}: usar baja lógica (DarDeBaja).");
            case EntityState.Modified:
                var activo = entrada.Property(nameof(Entidad.Activo));
                if (activo.IsModified && (bool)activo.OriginalValue! && !(bool)activo.CurrentValue!)
                {
                    return AccionAuditoria.Baja;
                }

                return entrada.Properties.Any(p => p.IsModified) ? AccionAuditoria.Modificacion : null;
            default:
                return null;
        }
    }

    private static string? SerializarCambios(EntityEntry<Entidad> entrada)
    {
        var ignorar = new[] { nameof(Entidad.CreadoEn), nameof(Entidad.ModificadoEn) };
        var cambios = new Dictionary<string, object?>();

        foreach (var propiedad in entrada.Properties)
        {
            var nombre = propiedad.Metadata.Name;
            if (ignorar.Contains(nombre))
            {
                continue;
            }

            if (entrada.State == EntityState.Added)
            {
                cambios[nombre] = new { despues = Legible(propiedad.CurrentValue) };
            }
            else if (propiedad.IsModified && !Equals(propiedad.OriginalValue, propiedad.CurrentValue))
            {
                cambios[nombre] = new { antes = Legible(propiedad.OriginalValue), despues = Legible(propiedad.CurrentValue) };
            }
        }

        return cambios.Count == 0 ? null : JsonSerializer.Serialize(cambios);
    }

    /// <summary>De un archivo (el logo) se anota el tamaño, no el contenido.</summary>
    private static object? Legible(object? valor) => valor is byte[] archivo ? $"(archivo de {archivo.Length / 1024m:0.#} KB)" : valor;
}
