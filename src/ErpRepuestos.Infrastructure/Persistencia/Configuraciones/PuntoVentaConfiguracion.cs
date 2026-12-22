using ErpRepuestos.Domain.Configuracion;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ErpRepuestos.Infrastructure.Persistencia.Configuraciones;

internal sealed class PuntoVentaConfiguracion : IEntityTypeConfiguration<PuntoVentaCircuito>
{
    public void Configure(EntityTypeBuilder<PuntoVentaCircuito> builder)
    {
        builder.ToTable("puntos_venta");
        builder.Property(p => p.Circuito).HasConversion<string>().HasMaxLength(10);
        builder.HasIndex(p => p.Circuito).IsUnique();
    }
}
