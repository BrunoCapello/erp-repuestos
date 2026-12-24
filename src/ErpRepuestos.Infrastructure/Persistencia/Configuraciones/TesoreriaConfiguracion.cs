using ErpRepuestos.Domain.Clientes;
using ErpRepuestos.Domain.Compras;
using ErpRepuestos.Domain.Tesoreria;
using ErpRepuestos.Domain.Ventas;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ErpRepuestos.Infrastructure.Persistencia.Configuraciones;

internal static class LineaPagoConfiguracion
{
    public static void ConfigurarLineaPago<T>(this EntityTypeBuilder<T> builder)
        where T : LineaPago
    {
        builder.Property(p => p.Medio).HasConversion<string>().HasMaxLength(20);
        builder.Property(p => p.Importe).HasPrecision(18, 2);
        builder.Property(p => p.MontoDolares).HasPrecision(18, 2);
        builder.Property(p => p.Cotizacion).HasPrecision(18, 4);
        builder.Property(p => p.Detalle).HasMaxLength(100);
        builder.Property(p => p.Numero).HasMaxLength(50);
        builder.HasOne<CuentaBancaria>().WithMany().HasForeignKey(p => p.CuentaBancariaId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ReciboConfiguracion : IEntityTypeConfiguration<Recibo>
{
    public void Configure(EntityTypeBuilder<Recibo> builder)
    {
        builder.ToTable("recibos");
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Circuito).HasConversion<string>().HasMaxLength(10);
        builder.HasIndex(r => new { r.Circuito, r.PuntoVenta, r.Numero }).IsUnique();
        builder.Property(r => r.Usuario).HasMaxLength(100);
        builder.Property(r => r.Cobrador).HasMaxLength(100);
        builder.Property(r => r.ClienteCodigo).HasMaxLength(15);
        builder.Property(r => r.RazonSocial).HasMaxLength(200);
        builder.Property(r => r.Cuit).HasMaxLength(11);
        builder.Property(r => r.Total).HasPrecision(18, 2);
        builder.Property(r => r.Descuento).HasPrecision(18, 2);
        builder.Property(r => r.ACuenta).HasPrecision(18, 2);
        builder.Property(r => r.Observaciones).HasMaxLength(1000);
        builder.Property(r => r.MotivoAnulacion).HasMaxLength(300);
        builder.Property(r => r.AnuladoPor).HasMaxLength(100);
        builder.Ignore(r => r.NumeroCompleto);
        builder.HasOne<Cliente>().WithMany().HasForeignKey(r => r.ClienteId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(r => new { r.ClienteId, r.Circuito });
        builder.HasIndex(r => r.Fecha);
        builder.HasMany(r => r.Aplicaciones).WithOne(a => a.Recibo).HasForeignKey(a => a.ReciboId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(r => r.Pagos).WithOne().HasForeignKey(p => p.ReciboId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class AplicacionReciboConfiguracion : IEntityTypeConfiguration<AplicacionRecibo>
{
    public void Configure(EntityTypeBuilder<AplicacionRecibo> builder)
    {
        builder.ToTable("aplicaciones_recibo", t => t.HasCheckConstraint("ck_aplicaciones_recibo_una_partida",
            "num_nonnulls(comprobante_id, recibo_origen_id, cheque_id, saldo_inicial_id) = 1"));
        builder.Property(a => a.Importe).HasPrecision(18, 2);
        builder.Property(a => a.Descuento).HasPrecision(18, 2);
        builder.HasOne<Comprobante>().WithMany().HasForeignKey(a => a.ComprobanteId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Recibo>().WithMany().HasForeignKey(a => a.ReciboOrigenId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Cheque>().WithMany().HasForeignKey(a => a.ChequeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SaldoInicial>().WithMany().HasForeignKey(a => a.SaldoInicialId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class SaldoInicialConfiguracion : IEntityTypeConfiguration<SaldoInicial>
{
    public void Configure(EntityTypeBuilder<SaldoInicial> builder)
    {
        builder.ToTable("saldos_iniciales", t => t.HasCheckConstraint("ck_saldos_iniciales_un_titular", "num_nonnulls(cliente_id, proveedor_id) = 1"));
        builder.Property(s => s.Id).ValueGeneratedNever();
        builder.Property(s => s.Circuito).HasConversion<string>().HasMaxLength(10);
        builder.Property(s => s.Tipo).HasMaxLength(10);
        builder.Property(s => s.Nombre).HasMaxLength(100);
        builder.Property(s => s.Numero).HasMaxLength(30);
        builder.Property(s => s.Importe).HasPrecision(18, 2);
        builder.Property(s => s.ClaveOrigen).HasMaxLength(100);
        builder.HasIndex(s => s.ClaveOrigen).IsUnique();
        builder.HasOne<Cliente>().WithMany().HasForeignKey(s => s.ClienteId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Proveedor>().WithMany().HasForeignKey(s => s.ProveedorId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class PagoReciboConfiguracion : IEntityTypeConfiguration<PagoRecibo>
{
    public void Configure(EntityTypeBuilder<PagoRecibo> builder)
    {
        builder.ToTable("pagos_recibo");
        builder.ConfigurarLineaPago();
    }
}

internal sealed class ChequeConfiguracion : IEntityTypeConfiguration<Cheque>
{
    public void Configure(EntityTypeBuilder<Cheque> builder)
    {
        builder.ToTable("cheques");
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Circuito).HasConversion<string>().HasMaxLength(10);
        builder.Property(c => c.Estado).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.Banco).HasMaxLength(100);
        builder.Property(c => c.CodigoBanco).HasMaxLength(NumeroCheque.LargoCodigo);
        builder.Property(c => c.Sucursal).HasMaxLength(100);
        builder.Property(c => c.CodigoSucursal).HasMaxLength(NumeroCheque.LargoCodigo);
        builder.Property(c => c.Numero).HasMaxLength(50);
        builder.Property(c => c.Importe).HasPrecision(18, 2);
        builder.Property(c => c.CodigoElectronico).HasMaxLength(50);
        builder.Property(c => c.Cuit).HasMaxLength(13);
        builder.Property(c => c.NumeroCuenta).HasMaxLength(50);
        builder.Property(c => c.Titular).HasMaxLength(200);
        builder.Property(c => c.ClienteCodigo).HasMaxLength(15);
        builder.Property(c => c.RazonSocial).HasMaxLength(200);
        builder.Property(c => c.Observaciones).HasMaxLength(1000);
        builder.Property(c => c.ClaveOrigen).HasMaxLength(100);
        builder.HasIndex(c => c.ClaveOrigen).IsUnique();
        builder.Property(c => c.MotivoRechazo).HasMaxLength(300);
        builder.Property(c => c.EntidadRechazo).HasMaxLength(200);
        builder.Property(c => c.Destino).HasMaxLength(200);
        builder.HasOne<CuentaBancaria>().WithMany().HasForeignKey(c => c.CuentaBancariaId).OnDelete(DeleteBehavior.Restrict);
        builder.Ignore(c => c.Diferido);
        builder.Ignore(c => c.NumeroCompleto);
        builder.HasOne<Cliente>().WithMany().HasForeignKey(c => c.ClienteId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Comprobante>().WithMany().HasForeignKey(c => c.ComprobanteId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Recibo>().WithMany().HasForeignKey(c => c.ReciboId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Proveedor>().WithMany().HasForeignKey(c => c.ProveedorId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PagoProveedor>().WithMany().HasForeignKey(c => c.PagoId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(c => new { c.Estado, c.FechaCheque });
        builder.HasIndex(c => c.ClienteId);
    }
}

internal sealed class SucursalBancoConfiguracion : IEntityTypeConfiguration<SucursalBanco>
{
    public void Configure(EntityTypeBuilder<SucursalBanco> builder)
    {
        builder.ToTable("sucursales_bancos");
        builder.Property(s => s.Codigo).HasMaxLength(NumeroCheque.LargoCodigo);
        builder.Property(s => s.Nombre).HasMaxLength(100);
        builder.Property(s => s.Direccion).HasMaxLength(200);
        builder.Property(s => s.Telefono).HasMaxLength(100);
        builder.HasOne(s => s.Banco).WithMany().HasForeignKey(s => s.BancoId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(s => new { s.BancoId, s.Codigo }).IsUnique();
    }
}

internal sealed class CuentaBancariaConfiguracion : IEntityTypeConfiguration<CuentaBancaria>
{
    public void Configure(EntityTypeBuilder<CuentaBancaria> builder)
    {
        builder.ToTable("cuentas_bancarias");
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Banco).HasMaxLength(100);
        builder.Property(c => c.Sucursal).HasMaxLength(100);
        builder.Property(c => c.Numero).HasMaxLength(50);
        builder.Property(c => c.Nombre).HasMaxLength(100);
        builder.HasIndex(c => c.Nombre).IsUnique();
        builder.Property(c => c.Cbu).HasMaxLength(50);
        builder.Property(c => c.Moneda).HasConversion<string>().HasMaxLength(10);
        builder.Property(c => c.CuentaContable).HasMaxLength(100);
    }
}

internal sealed class ChequeraConfiguracion : IEntityTypeConfiguration<Chequera>
{
    public void Configure(EntityTypeBuilder<Chequera> builder)
    {
        builder.ToTable("chequeras");
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Numero).HasMaxLength(50);
        builder.Ignore(c => c.Cantidad);
        builder.HasOne(c => c.Cuenta).WithMany().HasForeignKey(c => c.CuentaBancariaId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ChequePropioConfiguracion : IEntityTypeConfiguration<ChequePropio>
{
    public void Configure(EntityTypeBuilder<ChequePropio> builder)
    {
        builder.ToTable("cheques_propios");
        builder.Property(c => c.Id).ValueGeneratedNever();
        builder.Property(c => c.Circuito).HasConversion<string>().HasMaxLength(10);
        builder.Property(c => c.Estado).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.Importe).HasPrecision(18, 2);
        builder.Property(c => c.Destinatario).HasMaxLength(200);
        builder.Property(c => c.Observaciones).HasMaxLength(1000);
        builder.Property(c => c.MotivoBaja).HasMaxLength(300);
        builder.Property(c => c.Usuario).HasMaxLength(100);
        builder.HasOne(c => c.Cuenta).WithMany().HasForeignKey(c => c.CuentaBancariaId).OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Proveedor>().WithMany().HasForeignKey(c => c.ProveedorId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PagoProveedor>().WithMany().HasForeignKey(c => c.PagoId).OnDelete(DeleteBehavior.Restrict);

        // Un número por cuenta: tampoco se reusa el de un cheque anulado, porque el papel ya está escrito.
        builder.HasIndex(c => new { c.CuentaBancariaId, c.Numero }).IsUnique();
        builder.HasIndex(c => new { c.Estado, c.FechaCheque });
    }
}

internal sealed class MovimientoFondosConfiguracion : IEntityTypeConfiguration<MovimientoFondos>
{
    public void Configure(EntityTypeBuilder<MovimientoFondos> builder)
    {
        builder.ToTable("movimientos_fondos");
        builder.Property(m => m.Id).ValueGeneratedNever();
        builder.Property(m => m.Circuito).HasConversion<string>().HasMaxLength(10);
        builder.Property(m => m.Usuario).HasMaxLength(100);
        builder.Property(m => m.Concepto).HasMaxLength(100);
        builder.Property(m => m.Detalle).HasMaxLength(300);
        builder.Property(m => m.Moneda).HasConversion<string>().HasMaxLength(10);
        builder.Property(m => m.Importe).HasPrecision(18, 2);
        builder.HasOne<CuentaBancaria>().WithMany().HasForeignKey(m => m.CuentaBancariaId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(m => new { m.CuentaBancariaId, m.Fecha });
    }
}
