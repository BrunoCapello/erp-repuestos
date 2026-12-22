using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Domain.Inventario;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ErpRepuestos.Infrastructure.Persistencia.Configuraciones;

internal sealed class StockDepositoConfiguracion : IEntityTypeConfiguration<StockDeposito>
{
    public void Configure(EntityTypeBuilder<StockDeposito> builder)
    {
        builder.ToTable("stock_depositos");
        builder.HasKey(s => new { s.ArticuloId, s.DepositoId });
        builder.Property(s => s.Cantidad).HasPrecision(18, 3);
        builder.Property(s => s.Version).IsRowVersion();
        builder.HasOne<Articulo>().WithMany().HasForeignKey(s => s.ArticuloId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Deposito>().WithMany().HasForeignKey(s => s.DepositoId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(s => s.DepositoId);
    }
}

internal sealed class MovimientoStockConfiguracion : IEntityTypeConfiguration<MovimientoStock>
{
    public void Configure(EntityTypeBuilder<MovimientoStock> builder)
    {
        builder.ToTable("movimientos_stock");
        builder.Property(m => m.Usuario).HasMaxLength(100);
        builder.Property(m => m.Tipo).HasConversion<string>().HasMaxLength(20);
        builder.Property(m => m.Motivo).HasConversion<string>().HasMaxLength(30);
        builder.Property(m => m.Cantidad).HasPrecision(18, 3);
        builder.Property(m => m.StockAnterior).HasPrecision(18, 3);
        builder.Property(m => m.StockNuevo).HasPrecision(18, 3);
        builder.Property(m => m.CostoUnitario).HasPrecision(18, 4);
        builder.Property(m => m.Observaciones).HasMaxLength(500);
        builder.HasOne<Articulo>().WithMany().HasForeignKey(m => m.ArticuloId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Deposito>().WithMany().HasForeignKey(m => m.DepositoId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(m => new { m.ArticuloId, m.RegistradoEn });
        builder.HasOne<Domain.Ventas.Comprobante>().WithMany().HasForeignKey(m => m.ComprobanteId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Domain.Compras.ComprobanteCompra>().WithMany().HasForeignKey(m => m.CompraId).OnDelete(DeleteBehavior.Restrict);
    }
}
