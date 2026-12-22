using ErpRepuestos.Domain.Compras;
using ErpRepuestos.Domain.Comun;
using ErpRepuestos.Domain.Inventario;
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

internal sealed class ComprobanteCompraConfiguracion : IEntityTypeConfiguration<ComprobanteCompra>
{
    public void Configure(EntityTypeBuilder<ComprobanteCompra> builder)
    {
        builder.ToTable("comprobantes_compra");
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Circuito).HasConversion<string>().HasMaxLength(10);
        builder.Property(c => c.Tipo).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.Letra).HasMaxLength(1);
        builder.Property(c => c.Usuario).HasMaxLength(100);
        builder.Property(c => c.ProveedorCodigo).HasMaxLength(CodigoVisible.LargoMaximo);
        builder.Property(c => c.RazonSocial).HasMaxLength(200);
        builder.Property(c => c.Cuit).HasMaxLength(11);
        builder.Property(c => c.CondicionIva).HasConversion<string>().HasMaxLength(30);
        builder.Property(c => c.Atencion).HasMaxLength(100);
        builder.Property(c => c.ClaseComprobante).HasMaxLength(100);
        builder.Property(c => c.CuentaContable).HasMaxLength(100);
        builder.Property(c => c.Transporte).HasMaxLength(100);
        builder.Property(c => c.Moneda).HasConversion<string>().HasMaxLength(10);
        builder.Property(c => c.Cotizacion).HasPrecision(18, 4);
        builder.Property(c => c.DescuentoPorcentaje).HasPrecision(5, 2);
        builder.Property(c => c.Neto).HasPrecision(18, 2);
        builder.Property(c => c.Exento).HasPrecision(18, 2);
        builder.Property(c => c.Iva).HasPrecision(18, 2);
        builder.Property(c => c.ImpuestosInternos).HasPrecision(18, 2);
        builder.Property(c => c.PercepcionIva).HasPrecision(18, 2);
        builder.Property(c => c.PercepcionIibb).HasPrecision(18, 2);
        builder.Property(c => c.Otros).HasPrecision(18, 2);
        builder.Property(c => c.Total).HasPrecision(18, 2);
        builder.Property(c => c.ImporteCuentaCorriente).HasPrecision(18, 2);
        builder.Property(c => c.Observaciones).HasMaxLength(1000);
        builder.Property(c => c.MotivoAnulacion).HasMaxLength(300);
        builder.Property(c => c.AnuladoPor).HasMaxLength(100);
        builder.Ignore(c => c.NumeroCompleto);
        builder.Ignore(c => c.Cambio);

        // El mismo papel no entra dos veces (salvo que el anterior se haya anulado).
        builder.HasIndex(c => new { c.ProveedorId, c.Circuito, c.Tipo, c.Letra, c.PuntoVenta, c.Numero }).IsUnique().HasFilter("not anulado and tipo <> 'OrdenCompra'");
        builder.HasIndex(c => new { c.Circuito, c.Numero }).IsUnique().HasFilter("tipo = 'OrdenCompra'");
        builder.HasIndex(c => c.Fecha);
        builder.HasOne<Proveedor>().WithMany().HasForeignKey(c => c.ProveedorId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Deposito>().WithMany().HasForeignKey(c => c.DepositoId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ComprobanteCompra>().WithMany().HasForeignKey(c => c.ComprobanteAsociadoId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(c => c.Items).WithOne(i => i.Comprobante).HasForeignKey(i => i.ComprobanteId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ItemCompraConfiguracion : IEntityTypeConfiguration<ItemCompra>
{
    public void Configure(EntityTypeBuilder<ItemCompra> builder)
    {
        builder.ToTable("items_compra");
        builder.Property(i => i.Codigo).HasMaxLength(CodigoVisible.LargoMaximo);
        builder.Property(i => i.Descripcion).HasMaxLength(200);
        builder.Property(i => i.Cantidad).HasPrecision(18, 3);
        builder.Property(i => i.CantidadRecibida).HasPrecision(18, 3);
        builder.Property(i => i.PrecioUnitario).HasPrecision(18, 4);
        builder.Property(i => i.PrecioAnterior).HasPrecision(18, 4);
        builder.Property(i => i.Bonificacion).HasPrecision(9, 4);
        builder.Property(i => i.PorcentajeIva).HasPrecision(5, 2);
        builder.Property(i => i.Total).HasPrecision(18, 2);
        builder.Property(i => i.CostoPesos).HasPrecision(18, 4);
        builder.Ignore(i => i.Pendiente);
        builder.HasOne<Domain.Articulos.Articulo>().WithMany().HasForeignKey(i => i.ArticuloId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ItemCompra>().WithMany().HasForeignKey(i => i.ItemOrdenId).OnDelete(DeleteBehavior.Restrict);
    }
}
