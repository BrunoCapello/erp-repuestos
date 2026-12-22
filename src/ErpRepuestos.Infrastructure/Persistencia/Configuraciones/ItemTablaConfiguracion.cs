using ErpRepuestos.Domain.Configuracion;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ErpRepuestos.Infrastructure.Persistencia.Configuraciones;

internal sealed class ItemTablaConfiguracion : IEntityTypeConfiguration<ItemTabla>
{
    public void Configure(EntityTypeBuilder<ItemTabla> builder)
    {
        builder.ToTable("tablas_auxiliares");
        builder.Property(t => t.Tipo).HasConversion<string>().HasMaxLength(30);
        builder.Property(t => t.Codigo).HasMaxLength(20);
        builder.Property(t => t.Nombre).HasMaxLength(ItemTabla.LargoNombre);
        builder.HasIndex(t => new { t.Tipo, t.Nombre }).IsUnique();
    }
}
