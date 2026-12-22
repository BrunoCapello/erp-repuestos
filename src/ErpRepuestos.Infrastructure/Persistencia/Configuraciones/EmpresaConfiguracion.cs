using ErpRepuestos.Domain.Configuracion;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ErpRepuestos.Infrastructure.Persistencia.Configuraciones;

internal sealed class EmpresaConfiguracion : IEntityTypeConfiguration<Empresa>
{
    public void Configure(EntityTypeBuilder<Empresa> builder)
    {
        builder.ToTable("empresa");
        builder.Property(e => e.Nombre).HasMaxLength(100);
        builder.Property(e => e.RazonSocial).HasMaxLength(100);
        builder.Property(e => e.Cuit).HasMaxLength(11);
        builder.Property(e => e.CondicionIva).HasConversion<string>().HasMaxLength(30);
        builder.Property(e => e.IngresosBrutos).HasMaxLength(30);
        builder.Property(e => e.Direccion).HasMaxLength(150);
        builder.Property(e => e.Localidad).HasMaxLength(100);
        builder.Property(e => e.Provincia).HasMaxLength(100);
        builder.Property(e => e.CodigoPostal).HasMaxLength(10);
        builder.Property(e => e.Telefono).HasMaxLength(50);
        builder.Property(e => e.Email).HasMaxLength(150);
        builder.Property(e => e.PrefijoCodigo).HasMaxLength(10);
        builder.Property(e => e.Pie).HasMaxLength(500);
    }
}
