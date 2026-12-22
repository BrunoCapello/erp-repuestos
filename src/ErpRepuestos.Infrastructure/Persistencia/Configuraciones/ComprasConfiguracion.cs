using ErpRepuestos.Domain.Compras;
using ErpRepuestos.Domain.Comun;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ErpRepuestos.Infrastructure.Persistencia.Configuraciones;

internal sealed class ProveedorConfiguracion : IEntityTypeConfiguration<Proveedor>
{
    public void Configure(EntityTypeBuilder<Proveedor> builder)
    {
        builder.ToTable("proveedores");
        builder.Property(p => p.Codigo).HasMaxLength(CodigoVisible.LargoMaximo);
        builder.HasIndex(p => p.Codigo).IsUnique();
        builder.HasIndex(p => p.CodigoNumero);
        builder.Property(p => p.RazonSocial).HasMaxLength(200);
        builder.Property(p => p.NombreFantasia).HasMaxLength(200);
        builder.Property(p => p.Cuit).HasMaxLength(11);
        builder.HasIndex(p => p.Cuit);
        builder.Property(p => p.CondicionIva).HasConversion<string>().HasMaxLength(30);
        builder.Property(p => p.IngresosBrutos).HasMaxLength(50);
        builder.Property(p => p.Direccion).HasMaxLength(200);
        builder.Property(p => p.Localidad).HasMaxLength(100);
        builder.Property(p => p.Provincia).HasMaxLength(100);
        builder.Property(p => p.CodigoPostal).HasMaxLength(20);
        builder.Property(p => p.Telefono).HasMaxLength(100);
        builder.Property(p => p.Fax).HasMaxLength(100);
        builder.Property(p => p.Contacto).HasMaxLength(100);
        builder.Property(p => p.Email).HasMaxLength(200);
        builder.Property(p => p.PaginaWeb).HasMaxLength(200);
        builder.Property(p => p.LimiteCredito).HasPrecision(18, 2);
        builder.Property(p => p.Bonificacion).HasPrecision(9, 4);
        builder.Property(p => p.ClaseComprobante).HasMaxLength(100);
        builder.Property(p => p.Transporte).HasMaxLength(100);
        builder.Property(p => p.Cbu).HasMaxLength(50);
        builder.Property(p => p.Observaciones).HasMaxLength(2000);
        builder.HasIndex(p => p.RazonSocial).HasMethod("gin").HasOperators("gin_trgm_ops");
    }
}
