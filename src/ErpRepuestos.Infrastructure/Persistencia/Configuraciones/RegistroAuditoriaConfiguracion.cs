using ErpRepuestos.Domain.Auditoria;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ErpRepuestos.Infrastructure.Persistencia.Configuraciones;

internal sealed class RegistroAuditoriaConfiguracion : IEntityTypeConfiguration<RegistroAuditoria>
{
    public void Configure(EntityTypeBuilder<RegistroAuditoria> builder)
    {
        builder.ToTable("auditoria");
        builder.Property(r => r.Usuario).HasMaxLength(256);
        builder.Property(r => r.Entidad).HasMaxLength(100);
        builder.Property(r => r.EntidadId).HasMaxLength(64);
        builder.Property(r => r.Accion).HasConversion<string>().HasMaxLength(20);
        builder.Property(r => r.Cambios).HasColumnType("jsonb");
        builder.HasIndex(r => r.Fecha);
        builder.HasIndex(r => new { r.Entidad, r.EntidadId });
    }
}
