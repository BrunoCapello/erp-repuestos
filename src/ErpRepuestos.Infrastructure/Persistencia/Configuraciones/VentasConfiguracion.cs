using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Domain.Clientes;
using ErpRepuestos.Domain.Inventario;
using ErpRepuestos.Domain.Ventas;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ErpRepuestos.Infrastructure.Persistencia.Configuraciones;

internal sealed class ComprobanteConfiguracion : IEntityTypeConfiguration<Comprobante>
{
    public void Configure(EntityTypeBuilder<Comprobante> builder)
    {
        builder.ToTable("comprobantes");
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Circuito).HasConversion<string>().HasMaxLength(10);
        builder.Property(c => c.Tipo).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.Letra).HasMaxLength(1);
        builder.Property(c => c.CondicionVenta).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.Flete).HasPrecision(18, 2);
        builder.Property(c => c.Moneda).HasConversion<string>().HasMaxLength(10);
        builder.Property(c => c.Cotizacion).HasPrecision(18, 4);
        builder.HasIndex(c => new { c.Circuito, c.Tipo, c.Letra, c.PuntoVenta, c.Numero }).IsUnique();
        builder.Property(c => c.Usuario).HasMaxLength(100);
        builder.Property(c => c.Vendedor).HasMaxLength(100);
        builder.Property(c => c.ClienteCodigo).HasMaxLength(15);
        builder.Property(c => c.RazonSocial).HasMaxLength(200);
        builder.Property(c => c.Cuit).HasMaxLength(11);
        builder.Property(c => c.CondicionIva).HasConversion<string>().HasMaxLength(30);
        builder.Property(c => c.Direccion).HasMaxLength(200);
        builder.Property(c => c.Lista).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.DescuentoPorcentaje).HasPrecision(5, 2);
        builder.Property(c => c.Neto).HasPrecision(18, 2);
        builder.Property(c => c.Iva21).HasPrecision(18, 2);
        builder.Property(c => c.Iva105).HasPrecision(18, 2);
        builder.Property(c => c.Exento).HasPrecision(18, 2);
        builder.Property(c => c.Total).HasPrecision(18, 2);
        builder.Property(c => c.ImporteCuentaCorriente).HasPrecision(18, 2);
        builder.Property(c => c.Observaciones).HasMaxLength(1000);
        builder.Property(c => c.Cae).HasMaxLength(20);
        builder.Property(c => c.ClaseComprobante).HasMaxLength(100);
        builder.Property(c => c.CuentaContable).HasMaxLength(100);
        builder.Property(c => c.Transporte).HasMaxLength(100);
        builder.Property(c => c.MotivoAnulacion).HasMaxLength(300);
        builder.Property(c => c.AnuladoPor).HasMaxLength(100);
        builder.Property(c => c.ImpuestosInternos).HasPrecision(18, 2);
        builder.OwnsMany(c => c.OtrasCuentas, o => o.ToJson("otras_cuentas"));
        builder.OwnsMany(c => c.CamposDinamicos, o => o.ToJson("campos_dinamicos"));
        builder.Ignore(c => c.NumeroCompleto);
        builder.HasOne<Cliente>().WithMany().HasForeignKey(c => c.ClienteId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Deposito>().WithMany().HasForeignKey(c => c.DepositoId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Comprobante>().WithMany().HasForeignKey(c => c.ComprobanteAsociadoId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(c => new { c.ClienteId, c.Circuito });
        builder.HasIndex(c => c.Fecha);
        builder.HasMany(c => c.Items).WithOne().HasForeignKey(i => i.ComprobanteId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(c => c.Pagos).WithOne().HasForeignKey(p => p.ComprobanteId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ItemComprobanteConfiguracion : IEntityTypeConfiguration<ItemComprobante>
{
    public void Configure(EntityTypeBuilder<ItemComprobante> builder)
    {
        builder.ToTable("items_comprobante");
        builder.Property(i => i.Codigo).HasMaxLength(15);
        builder.Property(i => i.Descripcion).HasMaxLength(300);
        builder.Property(i => i.Cantidad).HasPrecision(18, 3);
        builder.Property(i => i.PrecioUnitarioNeto).HasPrecision(18, 4);
        builder.Property(i => i.PrecioListaNeto).HasPrecision(18, 4);
        builder.Property(i => i.Bonificacion).HasPrecision(5, 2);
        builder.Property(i => i.AlicuotaIva).HasConversion<string>().HasMaxLength(20);
        builder.Property(i => i.TotalNeto).HasPrecision(18, 2);
        builder.HasOne<Domain.Articulos.Articulo>().WithMany().HasForeignKey(i => i.ArticuloId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(i => i.ArticuloId);
        builder.Property(i => i.ImpuestoInterno).HasPrecision(5, 2);
        builder.Property(i => i.CantidadFacturada).HasPrecision(18, 3);
        builder.Property(i => i.CantidadConfirmada).HasPrecision(18, 3);
        builder.Ignore(i => i.Pendiente);
        builder.HasOne<ItemComprobante>().WithMany().HasForeignKey(i => i.ItemOrigenId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(i => i.ItemOrigenId);
    }
}

internal sealed class PagoComprobanteConfiguracion : IEntityTypeConfiguration<PagoComprobante>
{
    public void Configure(EntityTypeBuilder<PagoComprobante> builder)
    {
        builder.ToTable("pagos_comprobante");
        builder.Property(p => p.Medio).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.Importe).HasPrecision(18, 2);
        builder.Property(p => p.MontoDolares).HasPrecision(18, 2);
        builder.Property(p => p.Cotizacion).HasPrecision(18, 4);
        builder.Property(p => p.Detalle).HasMaxLength(100);
        builder.Property(p => p.Numero).HasMaxLength(50);
    }
}

internal sealed class NumeradorConfiguracion : IEntityTypeConfiguration<Numerador>
{
    public void Configure(EntityTypeBuilder<Numerador> builder)
    {
        builder.ToTable("numeradores");
        builder.HasKey(n => new { n.Circuito, n.Tipo, n.Letra, n.PuntoVenta });
        builder.Property(n => n.Circuito).HasConversion<string>().HasMaxLength(10);
        builder.Property(n => n.Tipo).HasConversion<string>().HasMaxLength(20);
        builder.Property(n => n.Letra).HasMaxLength(1);
    }
}

internal sealed class ClaveModoConfiguracion : IEntityTypeConfiguration<ClaveModo>
{
    public void Configure(EntityTypeBuilder<ClaveModo> builder)
    {
        builder.ToTable("claves_modo");
        builder.HasKey(c => c.Modo);
        builder.Property(c => c.Modo).HasConversion<string>().HasMaxLength(10);
        builder.Property(c => c.Hash).HasMaxLength(500);
    }
}
