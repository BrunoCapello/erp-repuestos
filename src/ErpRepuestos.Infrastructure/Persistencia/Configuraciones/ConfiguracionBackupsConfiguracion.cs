using ErpRepuestos.Domain.Configuracion;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ErpRepuestos.Infrastructure.Persistencia.Configuraciones;

internal sealed class ConfiguracionBackupsConfiguracion : IEntityTypeConfiguration<ConfiguracionBackups>
{
    public void Configure(EntityTypeBuilder<ConfiguracionBackups> builder)
    {
        builder.ToTable("configuracion_backups");
        builder.Property(c => c.Carpeta).HasMaxLength(500);
        builder.Property(c => c.SegundaCarpeta).HasMaxLength(500);
        builder.Property(c => c.UltimoError).HasMaxLength(1000);
    }
}
