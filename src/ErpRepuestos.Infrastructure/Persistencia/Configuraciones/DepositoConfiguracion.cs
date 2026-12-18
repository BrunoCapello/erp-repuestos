using ErpRepuestos.Domain.Inventario;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ErpRepuestos.Infrastructure.Persistencia.Configuraciones;

internal sealed class DepositoConfiguracion : IEntityTypeConfiguration<Deposito>
{
    public void Configure(EntityTypeBuilder<Deposito> builder)
    {
        builder.ToTable("depositos");
        builder.Property(d => d.Nombre).HasMaxLength(100);
        builder.Property(d => d.Direccion).HasMaxLength(200);
        builder.HasIndex(d => d.Nombre).IsUnique();
    }
}
