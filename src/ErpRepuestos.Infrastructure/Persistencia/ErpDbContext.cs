using ErpRepuestos.Domain.Auditoria;
using ErpRepuestos.Domain.Inventario;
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

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // Tablas de seguridad con nombres en castellano.
        builder.Entity<Usuario>().ToTable("usuarios");
        builder.Entity<Rol>().ToTable("roles");
        builder.Entity<IdentityUserRole<Guid>>().ToTable("usuarios_roles");
        builder.Entity<IdentityRoleClaim<Guid>>().ToTable("roles_permisos");
        builder.Entity<IdentityUserClaim<Guid>>().ToTable("usuarios_claims");
        builder.Entity<IdentityUserLogin<Guid>>().ToTable("usuarios_logins");
        builder.Entity<IdentityUserToken<Guid>>().ToTable("usuarios_tokens");

        builder.ApplyConfigurationsFromAssembly(typeof(ErpDbContext).Assembly);
    }
}
