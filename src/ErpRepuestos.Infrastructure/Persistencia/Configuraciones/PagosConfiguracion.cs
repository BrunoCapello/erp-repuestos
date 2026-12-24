using ErpRepuestos.Domain.Compras;
using ErpRepuestos.Domain.Tesoreria;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ErpRepuestos.Infrastructure.Persistencia.Configuraciones;

internal sealed class PagoProveedorConfiguracion : IEntityTypeConfiguration<PagoProveedor>
{
    public void Configure(EntityTypeBuilder<PagoProveedor> builder)
    {
        builder.ToTable("pagos_proveedor");
        builder.Property(p => p.Id).ValueGeneratedNever();
        builder.Property(p => p.Circuito).HasConversion<string>().HasMaxLength(10);
        builder.HasIndex(p => new { p.Circuito, p.PuntoVenta, p.Numero }).IsUnique();
        builder.Property(p => p.Usuario).HasMaxLength(100);
        builder.Property(p => p.Responsable).HasMaxLength(100);
        builder.Property(p => p.ProveedorCodigo).HasMaxLength(15);
        builder.Property(p => p.RazonSocial).HasMaxLength(200);
        builder.Property(p => p.Cuit).HasMaxLength(11);
        builder.Property(p => p.Total).HasPrecision(18, 2);
        builder.Property(p => p.Descuento).HasPrecision(18, 2);
        builder.Property(p => p.ACuenta).HasPrecision(18, 2);
        builder.Property(p => p.Observaciones).HasMaxLength(1000);
        builder.Property(p => p.MotivoAnulacion).HasMaxLength(300);
        builder.Property(p => p.AnuladoPor).HasMaxLength(100);
        builder.Ignore(p => p.NumeroCompleto);
        builder.HasOne<Proveedor>().WithMany().HasForeignKey(p => p.ProveedorId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(p => new { p.ProveedorId, p.Circuito });
        builder.HasIndex(p => p.Fecha);
        builder.HasMany(p => p.Aplicaciones).WithOne(a => a.Pago).HasForeignKey(a => a.PagoId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(p => p.Medios).WithOne().HasForeignKey(m => m.PagoId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class AplicacionPagoConfiguracion : IEntityTypeConfiguration<AplicacionPago>
{
    public void Configure(EntityTypeBuilder<AplicacionPago> builder)
    {
        builder.ToTable("aplicaciones_pago", t => t.HasCheckConstraint("ck_aplicaciones_pago_una_partida",
            "num_nonnulls(compra_id, pago_origen_id, cheque_id, cheque_propio_id, saldo_inicial_id) = 1"));
        builder.Property(a => a.Importe).HasPrecision(18, 2);
        builder.Property(a => a.Descuento).HasPrecision(18, 2);
        builder.HasOne<ComprobanteCompra>().WithMany().HasForeignKey(a => a.CompraId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PagoProveedor>().WithMany().HasForeignKey(a => a.PagoOrigenId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Cheque>().WithMany().HasForeignKey(a => a.ChequeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ChequePropio>().WithMany().HasForeignKey(a => a.ChequePropioId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SaldoInicial>().WithMany().HasForeignKey(a => a.SaldoInicialId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class MedioPagoProveedorConfiguracion : IEntityTypeConfiguration<MedioPagoProveedor>
{
    public void Configure(EntityTypeBuilder<MedioPagoProveedor> builder)
    {
        builder.ToTable("medios_pago_proveedor");
        builder.ConfigurarLineaPago();
        builder.HasOne<Cheque>().WithMany().HasForeignKey(m => m.ChequeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ChequePropio>().WithMany().HasForeignKey(m => m.ChequePropioId).OnDelete(DeleteBehavior.Restrict);
    }
}
