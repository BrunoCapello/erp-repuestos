using ErpRepuestos.Domain.Articulos;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ErpRepuestos.Infrastructure.Persistencia.Configuraciones;

internal sealed class ArticuloConfiguracion : IEntityTypeConfiguration<Articulo>
{
    public void Configure(EntityTypeBuilder<Articulo> builder)
    {
        builder.ToTable("articulos");
        builder.Property(a => a.Codigo).HasMaxLength(Articulo.LargoMaximoCodigo);
        builder.HasIndex(a => a.Codigo).IsUnique();
        builder.HasIndex(a => a.CodigoNumero);
        builder.Property(a => a.Ubicacion).HasMaxLength(Articulo.LargoMaximoUbicacion);
        builder.HasIndex(a => a.Ubicacion);
        builder.Property(a => a.Descripcion).HasMaxLength(200);
        builder.Property(a => a.MonedaCosto).HasConversion<string>().HasMaxLength(10);
        builder.Property(a => a.AlicuotaIva).HasConversion<string>().HasMaxLength(10);
        builder.Property(a => a.Costo).HasPrecision(18, 4);
        builder.Property(a => a.MargenPublico).HasPrecision(9, 4);
        builder.Property(a => a.MargenMayorista).HasPrecision(9, 4);
        builder.Property(a => a.MargenMecanicos).HasPrecision(9, 4);
        builder.Property(a => a.DescuentoMaximoPublico).HasPrecision(5, 2);
        builder.Property(a => a.DescuentoMaximoMayorista).HasPrecision(5, 2);
        builder.Property(a => a.DescuentoMaximoMecanicos).HasPrecision(5, 2);
        builder.Property(a => a.CostoPromedio).HasPrecision(18, 4);
        builder.Property(a => a.ImpuestoInterno).HasPrecision(5, 2);
        builder.Property(a => a.StockMinimo).HasPrecision(18, 3);
        builder.Property(a => a.StockOptimo).HasPrecision(18, 3);
        builder.Property(a => a.StockMaximo).HasPrecision(18, 3);
        builder.Property(a => a.PosicionArancelaria).HasMaxLength(Articulo.LargoMaximoPosicionArancelaria);
        builder.Property(a => a.CodigoBarras).HasMaxLength(50);
        builder.Property(a => a.Aplicaciones).HasMaxLength(2000);
        builder.Property(a => a.Observaciones).HasMaxLength(2000);
        builder.Property(a => a.DescripcionWeb).HasMaxLength(4000);
        builder.HasIndex(a => a.CodigoBarras);

        // Búsqueda por partes de palabras ("pastill fre") con índices de trigramas.
        builder.HasIndex(a => a.Descripcion).HasMethod("gin").HasOperators("gin_trgm_ops");
        builder.HasIndex(a => a.Aplicaciones).HasMethod("gin").HasOperators("gin_trgm_ops");
        builder.HasIndex(a => a.CodigosAlternativos).HasMethod("gin");

        builder.HasOne(a => a.Rubro).WithMany().HasForeignKey(a => a.RubroId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(a => a.Familia).WithMany().HasForeignKey(a => a.FamiliaId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(a => a.Marca).WithMany().HasForeignKey(a => a.MarcaId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class FotoArticuloConfiguracion : IEntityTypeConfiguration<FotoArticulo>
{
    public void Configure(EntityTypeBuilder<FotoArticulo> builder)
    {
        builder.ToTable("fotos_articulo");
        builder.HasKey(f => f.ArticuloId);
        builder.Property(f => f.ArticuloId).ValueGeneratedNever();
        builder.HasOne<Articulo>().WithOne().HasForeignKey<FotoArticulo>(f => f.ArticuloId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class ArticuloProveedorConfiguracion : IEntityTypeConfiguration<ArticuloProveedor>
{
    public void Configure(EntityTypeBuilder<ArticuloProveedor> builder)
    {
        builder.ToTable("articulos_proveedor");
        builder.HasKey(v => new { v.ArticuloId, v.ProveedorId });
        builder.Property(v => v.CodigoArticulo).HasMaxLength(ArticuloProveedor.LargoMaximoCodigo);
        builder.Property(v => v.Precio).HasPrecision(18, 4);
        builder.Property(v => v.MonedaPrecio).HasDefaultValue(Moneda.Pesos).HasSentinel(Moneda.Pesos);
        builder.HasIndex(v => v.CodigoArticulo).HasMethod("gin").HasOperators("gin_trgm_ops");
        builder.HasOne(v => v.Articulo).WithMany(a => a.Proveedores).HasForeignKey(v => v.ArticuloId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(v => v.Proveedor).WithMany().HasForeignKey(v => v.ProveedorId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class RubroConfiguracion : IEntityTypeConfiguration<Rubro>
{
    public void Configure(EntityTypeBuilder<Rubro> builder)
    {
        builder.ToTable("rubros");
        builder.Property(r => r.Nombre).HasMaxLength(100);
        builder.HasIndex(r => r.Nombre).IsUnique();
    }
}

internal sealed class FamiliaConfiguracion : IEntityTypeConfiguration<Familia>
{
    public void Configure(EntityTypeBuilder<Familia> builder)
    {
        builder.ToTable("familias");
        builder.Property(f => f.Nombre).HasMaxLength(100);
        builder.HasIndex(f => f.Nombre).IsUnique();
    }
}

internal sealed class MarcaConfiguracion : IEntityTypeConfiguration<Marca>
{
    public void Configure(EntityTypeBuilder<Marca> builder)
    {
        builder.ToTable("marcas");
        builder.Property(m => m.Nombre).HasMaxLength(100);
        builder.HasIndex(m => m.Nombre).IsUnique();
    }
}

internal sealed class CotizacionDolarConfiguracion : IEntityTypeConfiguration<CotizacionDolar>
{
    public void Configure(EntityTypeBuilder<CotizacionDolar> builder)
    {
        builder.ToTable("cotizaciones_dolar");
        builder.Property(c => c.Valor).HasPrecision(18, 4);
        builder.Property(c => c.Usuario).HasMaxLength(256);
        builder.HasIndex(c => c.Fecha);
    }
}

internal sealed class TramoPrecioConfiguracion : IEntityTypeConfiguration<TramoPrecio>
{
    public void Configure(EntityTypeBuilder<TramoPrecio> builder)
    {
        builder.ToTable("tramos_precio");
        builder.Property(t => t.CostoDesde).HasPrecision(18, 4);
        builder.Property(t => t.MargenPublico).HasPrecision(9, 4);
        builder.Property(t => t.MargenMayorista).HasPrecision(9, 4);
        builder.Property(t => t.MargenMecanicos).HasPrecision(9, 4);
    }
}
