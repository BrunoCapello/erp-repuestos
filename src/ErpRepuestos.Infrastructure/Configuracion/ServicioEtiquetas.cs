using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Domain.Configuracion;
using ErpRepuestos.Infrastructure.Comun;
using ErpRepuestos.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace ErpRepuestos.Infrastructure.Configuracion;

/// <summary>El formato de las etiquetas, compartido por todas las PC.</summary>
public sealed class ServicioEtiquetas(ErpDbContext contexto)
{
    private const decimal AnchoA4 = 210;
    private const decimal AltoA4 = 297;

    public async Task<DatosEtiquetasDto> ObtenerAsync(CancellationToken ct = default)
    {
        var formato = await contexto.FormatosEtiquetas.AsNoTracking().OrderBy(f => f.CreadoEn).FirstOrDefaultAsync(ct);
        var empresa = await contexto.Empresas.AsNoTracking().OrderBy(e => e.CreadoEn).Select(e => new { e.Nombre, e.Logo, e.PrefijoCodigo }).FirstOrDefaultAsync(ct);
        return new DatosEtiquetasDto(formato is null ? new FormatoEtiquetasDto() : ADto(formato), empresa?.Nombre ?? "", empresa?.Logo, empresa?.PrefijoCodigo ?? "");
    }

    public async Task<Resultado<FormatoEtiquetasDto>> GuardarAsync(FormatoEtiquetasDto d, CancellationToken ct = default)
    {
        if (d.Columnas is < 1 or > 20 || d.Filas is < 1 or > 40)
        {
            return Invalido("Una plancha lleva de 1 a 20 columnas y de 1 a 40 filas.");
        }

        if (d.Ancho < 20 || d.Alto < 10)
        {
            return Invalido("La etiqueta más chica que se puede imprimir es de 20 x 10 mm.");
        }

        if (d.Izquierda < 0 || d.Arriba < 0 || d.EntreColumnas < 0 || d.EntreFilas < 0)
        {
            return Invalido("Los márgenes y los espacios no pueden ser negativos.");
        }

        if (d.Izquierda + d.Columnas * d.Ancho + (d.Columnas - 1) * d.EntreColumnas > AnchoA4)
        {
            return Invalido($"No entra a lo ancho: una hoja A4 mide {AnchoA4:0} mm.");
        }

        if (d.Arriba + d.Filas * d.Alto + (d.Filas - 1) * d.EntreFilas > AltoA4)
        {
            return Invalido($"No entra a lo alto: una hoja A4 mide {AltoA4:0} mm.");
        }

        await using var transaccion = await contexto.Database.BeginTransactionAsync(ct);
        await contexto.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(hashtext('formato_etiquetas'))", ct);
        var formato = await contexto.FormatosEtiquetas.OrderBy(f => f.CreadoEn).FirstOrDefaultAsync(ct);
        if (formato is null)
        {
            contexto.FormatosEtiquetas.Add(formato = new FormatoEtiquetas());
        }

        formato.Columnas = d.Columnas;
        formato.Filas = d.Filas;
        formato.Ancho = d.Ancho;
        formato.Alto = d.Alto;
        formato.Izquierda = d.Izquierda;
        formato.Arriba = d.Arriba;
        formato.EntreColumnas = d.EntreColumnas;
        formato.EntreFilas = d.EntreFilas;
        formato.ConLogo = d.ConLogo;
        formato.ConPrecio = d.ConPrecio;
        formato.ConBordes = d.ConBordes;
        await contexto.SaveChangesAsync(ct);
        await transaccion.CommitAsync(ct);
        return Resultado<FormatoEtiquetasDto>.Ok(ADto(formato));
    }

    private static Resultado<FormatoEtiquetasDto> Invalido(string mensaje) => Resultado<FormatoEtiquetasDto>.Invalido("formato", mensaje);

    private static FormatoEtiquetasDto ADto(FormatoEtiquetas f) =>
        new(f.Columnas, f.Filas, f.Ancho, f.Alto, f.Izquierda, f.Arriba, f.EntreColumnas, f.EntreFilas, f.ConLogo, f.ConPrecio, f.ConBordes);
}
