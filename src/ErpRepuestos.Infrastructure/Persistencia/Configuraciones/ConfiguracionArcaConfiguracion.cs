using ErpRepuestos.Domain.Configuracion;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ErpRepuestos.Infrastructure.Persistencia.Configuraciones;

internal sealed class ConfiguracionArcaConfiguracion : IEntityTypeConfiguration<ConfiguracionArca>
{
    public void Configure(EntityTypeBuilder<ConfiguracionArca> builder) => builder.ToTable("configuracion_arca");
}
