using ErpRepuestos.Domain.Comun;
using ErpRepuestos.Domain.Clientes;
using ErpRepuestos.Domain.Configuracion;
using ErpRepuestos.Domain.Ventas;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ErpRepuestos.Infrastructure.Persistencia.Configuraciones;

internal sealed class ClienteConfiguracion : IEntityTypeConfiguration<Cliente>
{
    public void Configure(EntityTypeBuilder<Cliente> builder)
    {
        builder.ToTable("clientes");
        builder.Property(c => c.Codigo).HasMaxLength(CodigoVisible.LargoMaximo);
        builder.HasIndex(c => c.Codigo).IsUnique();
        builder.HasIndex(c => c.CodigoNumero);
        builder.Property(c => c.RazonSocial).HasMaxLength(200);
        builder.Property(c => c.NombreFantasia).HasMaxLength(200);
        builder.Property(c => c.Cuit).HasMaxLength(11);
        builder.Property(c => c.CondicionIva).HasConversion<string>().HasMaxLength(30);
        builder.Property(c => c.Direccion).HasMaxLength(200);
        builder.Property(c => c.Localidad).HasMaxLength(100);
        builder.Property(c => c.Provincia).HasMaxLength(100);
        builder.Property(c => c.CodigoPostal).HasMaxLength(20);
        builder.Property(c => c.Telefono).HasMaxLength(100);
        builder.Property(c => c.Email).HasMaxLength(200);
        builder.Property(c => c.Lista).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.Descuento).HasPrecision(9, 4);
        builder.Property(c => c.Recargo).HasPrecision(9, 4);
        builder.Property(c => c.LimiteCredito).HasPrecision(18, 2);
        builder.Property(c => c.Observaciones).HasMaxLength(2000);
        builder.Property(c => c.Vendedor).HasMaxLength(50);
        builder.Property(c => c.Documento).HasMaxLength(20);
        builder.Property(c => c.IngresosBrutos).HasMaxLength(30);
        builder.Property(c => c.Zona).HasMaxLength(ItemTabla.LargoNombre);
        builder.Property(c => c.Transporte).HasMaxLength(ItemTabla.LargoNombre);
        builder.Property(c => c.Barrio).HasMaxLength(100);
        builder.Property(c => c.Celular).HasMaxLength(100);
        builder.Property(c => c.Facturable).HasDefaultValue(true).HasSentinel(true);
        builder.Property(c => c.CondicionHabitual).HasConversion<string>().HasMaxLength(20)
            .HasDefaultValue(CondicionVenta.CuentaCorriente).HasSentinel(CondicionVenta.CuentaCorriente);
        builder.Property(c => c.UsuarioAlta).HasMaxLength(50);
        builder.HasMany(c => c.Descuentos).WithOne().HasForeignKey(d => d.ClienteId).OnDelete(DeleteBehavior.Cascade);
        builder.Ignore(c => c.Coeficiente);
        builder.HasIndex(c => c.Cuit);
        builder.HasIndex(c => c.RazonSocial).HasMethod("gin").HasOperators("gin_trgm_ops");
    }
}

internal sealed class DescuentoClienteConfiguracion : IEntityTypeConfiguration<DescuentoCliente>
{
    public void Configure(EntityTypeBuilder<DescuentoCliente> builder)
    {
        builder.ToTable("descuentos_cliente");
        builder.HasKey(d => new { d.ClienteId, d.Tipo, d.ReferenciaId });
        builder.Property(d => d.Tipo).HasConversion<string>().HasMaxLength(20);
        builder.Property(d => d.Porcentaje).HasPrecision(7, 4);
    }
}
