using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Domain.Auditoria;
using ErpRepuestos.Domain.Clientes;
using ErpRepuestos.Domain.Compras;
using ErpRepuestos.Domain.Configuracion;
using ErpRepuestos.Domain.Inventario;
using ErpRepuestos.Domain.Tesoreria;
using ErpRepuestos.Domain.Ventas;
using ErpRepuestos.Infrastructure.Seguridad;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace ErpRepuestos.Infrastructure.Persistencia;

public class ErpDbContext(DbContextOptions<ErpDbContext> options)
    : IdentityDbContext<Usuario, Rol, Guid>(options)
{
    public DbSet<RegistroAuditoria> Auditoria => Set<RegistroAuditoria>();

    public DbSet<Deposito> Depositos => Set<Deposito>();

    public DbSet<StockDeposito> Stock => Set<StockDeposito>();

    public DbSet<MovimientoStock> MovimientosStock => Set<MovimientoStock>();

    public DbSet<Articulo> Articulos => Set<Articulo>();

    public DbSet<FotoArticulo> FotosArticulo => Set<FotoArticulo>();

    public DbSet<ArticuloProveedor> ArticulosProveedor => Set<ArticuloProveedor>();

    public DbSet<Cliente> Clientes => Set<Cliente>();

    public DbSet<DescuentoCliente> DescuentosCliente => Set<DescuentoCliente>();

    public DbSet<Proveedor> Proveedores => Set<Proveedor>();

    public DbSet<ComprobanteCompra> Compras => Set<ComprobanteCompra>();

    public DbSet<ItemCompra> ItemsCompra => Set<ItemCompra>();

    public DbSet<Rubro> Rubros => Set<Rubro>();

    public DbSet<Familia> Familias => Set<Familia>();

    public DbSet<Marca> Marcas => Set<Marca>();

    public DbSet<CotizacionDolar> CotizacionesDolar => Set<CotizacionDolar>();

    public DbSet<TramoPrecio> TramosPrecio => Set<TramoPrecio>();

    public DbSet<Comprobante> Comprobantes => Set<Comprobante>();

    public DbSet<Recibo> Recibos => Set<Recibo>();

    public DbSet<AplicacionRecibo> AplicacionesRecibo => Set<AplicacionRecibo>();
    public DbSet<SaldoInicial> SaldosIniciales => Set<SaldoInicial>();

    public DbSet<Cheque> Cheques => Set<Cheque>();

    public DbSet<CuentaBancaria> CuentasBancarias => Set<CuentaBancaria>();

    public DbSet<Chequera> Chequeras => Set<Chequera>();

    public DbSet<PagoProveedor> PagosProveedor => Set<PagoProveedor>();

    public DbSet<AplicacionPago> AplicacionesPago => Set<AplicacionPago>();

    public DbSet<ChequePropio> ChequesPropios => Set<ChequePropio>();

    public DbSet<MovimientoFondos> MovimientosFondos => Set<MovimientoFondos>();

    public DbSet<FormatoEtiquetas> FormatosEtiquetas => Set<FormatoEtiquetas>();

    public DbSet<ConfiguracionBackups> ConfiguracionesBackups => Set<ConfiguracionBackups>();

    public DbSet<ConfiguracionArca> ConfiguracionesArca => Set<ConfiguracionArca>();

    public DbSet<PuntoVentaCircuito> PuntosVenta => Set<PuntoVentaCircuito>();

    public DbSet<Numerador> Numeradores => Set<Numerador>();

    public DbSet<ItemTabla> TablasAuxiliares => Set<ItemTabla>();

    public DbSet<SucursalBanco> SucursalesBancos => Set<SucursalBanco>();

    public DbSet<Empresa> Empresas => Set<Empresa>();

    public DbSet<ClaveModo> ClavesModo => Set<ClaveModo>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // Trigramas para buscar artículos por partes de palabras.
        builder.HasPostgresExtension("pg_trgm");

        // Tablas de seguridad con nombres en castellano.
        builder.Entity<Usuario>().ToTable("usuarios");
        builder.Entity<Usuario>().Property(u => u.Comision).HasPrecision(5, 2);
        builder.Entity<Usuario>().Property(u => u.CodigoVendedor).HasMaxLength(10);
        builder.Entity<Usuario>().HasIndex(u => u.CodigoVendedor).IsUnique();
        builder.Entity<Rol>().ToTable("roles");
        builder.Entity<IdentityUserRole<Guid>>().ToTable("usuarios_roles");
        builder.Entity<IdentityRoleClaim<Guid>>().ToTable("roles_permisos");
        builder.Entity<IdentityUserClaim<Guid>>().ToTable("usuarios_claims");
        builder.Entity<IdentityUserLogin<Guid>>().ToTable("usuarios_logins");
        builder.Entity<IdentityUserToken<Guid>>().ToTable("usuarios_tokens");

        builder.ApplyConfigurationsFromAssembly(typeof(ErpDbContext).Assembly);
    }
}
