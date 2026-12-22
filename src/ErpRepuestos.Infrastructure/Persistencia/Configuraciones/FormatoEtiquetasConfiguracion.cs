using ErpRepuestos.Domain.Configuracion;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ErpRepuestos.Infrastructure.Persistencia.Configuraciones;

internal sealed class FormatoEtiquetasConfiguracion : IEntityTypeConfiguration<FormatoEtiquetas>
{
    public void Configure(EntityTypeBuilder<FormatoEtiquetas> builder)
    {
        builder.ToTable("formato_etiquetas");
        builder.Property(f => f.Ancho).HasPrecision(6, 2);
        builder.Property(f => f.Alto).HasPrecision(6, 2);
        builder.Property(f => f.Izquierda).HasPrecision(6, 2);
        builder.Property(f => f.Arriba).HasPrecision(6, 2);
        builder.Property(f => f.EntreColumnas).HasPrecision(6, 2);
        builder.Property(f => f.EntreFilas).HasPrecision(6, 2);
    }
}
