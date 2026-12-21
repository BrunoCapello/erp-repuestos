using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Infrastructure.Comun;
using ErpRepuestos.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ErpRepuestos.Infrastructure.Articulos;

/// <summary>
/// Alta, edición, baja y búsqueda de artículos. Los precios se calculan al vuelo con la tabla de tramos y la
/// cotización vigente, así cambiar el dólar o un porcentaje actualiza todos los precios sin tocar cada artículo.
/// </summary>
public sealed class ServicioArticulos(ErpDbContext contexto, ServicioTablaPrecios precios)
{
    public const int TamanoMaximo = 200;

    /// <summary>
    /// Busca por cada palabra del texto en descripción, aplicaciones, marca, códigos alternativos y código de barras.
    /// Todas las palabras tienen que aparecer. Si el texto es un número, el artículo con ese código sale primero.
    /// </summary>
    public async Task<PaginaDto<ArticuloResumenDto>> BuscarAsync(FiltroArticulosDto filtro, CancellationToken ct = default)
    {
        var pagina = Math.Max(1, filtro.Pagina ?? 1);
        var tamano = Math.Clamp(filtro.Tamano ?? 50, 1, TamanoMaximo);

        var consulta = contexto.Articulos.AsNoTracking();
        if (filtro.Inactivos != true)
        {
            consulta = consulta.Where(a => a.Activo);
        }

        if (filtro.Rubro is { } r)
        {
            consulta = consulta.Where(a => a.RubroId == r);
        }

        if (filtro.Familia is { } f)
        {
            consulta = consulta.Where(a => a.FamiliaId == f);
        }

        if (filtro.Marca is { } m)
        {
            consulta = consulta.Where(a => a.MarcaId == m);
        }

        if (filtro.CodigoDesde is { } cd)
        {
            consulta = consulta.Where(a => a.Codigo >= cd);
        }

        if (filtro.CodigoHasta is { } ch)
        {
            consulta = consulta.Where(a => a.Codigo <= ch);
        }

        if (filtro.AltaDesde is { } ad)
        {
            var desde = ad.ToUniversalTime();
            consulta = consulta.Where(a => a.CreadoEn >= desde);
        }

        if (filtro.AltaHasta is { } ah)
        {
            var hasta = ah.ToUniversalTime();
            consulta = consulta.Where(a => a.CreadoEn < hasta);
        }

        if (filtro.SoloWeb == true)
        {
            consulta = consulta.Where(a => a.PublicarWeb);
        }

        foreach (var palabra in Palabras(filtro.Descripcion))
        {
            var patron = $"%{EscaparLike(palabra)}%";
            consulta = consulta.Where(a => EF.Functions.ILike(a.Descripcion, patron));
        }

        if (!string.IsNullOrWhiteSpace(filtro.CodigoBarras))
        {
            var prefijo = $"{EscaparLike(filtro.CodigoBarras.Trim())}%";
            consulta = consulta.Where(a => a.CodigoBarras != null && EF.Functions.ILike(a.CodigoBarras, prefijo));
        }

        var texto = filtro.Texto;
        var limpio = texto?.Trim() ?? "";
        int? codigoExacto = int.TryParse(limpio, out var n) ? n : null;
        foreach (var palabra in limpio.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var patron = $"%{EscaparLike(palabra)}%";
            int? comoCodigo = int.TryParse(palabra, out var c) ? c : null;
            consulta = consulta.Where(a =>
                a.Codigo == comoCodigo
                || EF.Functions.ILike(a.Descripcion, patron)
                || (a.Aplicaciones != null && EF.Functions.ILike(a.Aplicaciones, patron))
                || (a.Marca != null && EF.Functions.ILike(a.Marca.Nombre, patron))
                || a.CodigoBarras == palabra
                || a.CodigosAlternativos.Any(alt => EF.Functions.ILike(alt, patron)));
        }

        var total = await consulta.CountAsync(ct);
        var filas = await consulta
            .OrderBy(a => a.Codigo == codigoExacto ? 0 : 1)
            .ThenBy(a => a.Descripcion)
            .Skip((pagina - 1) * tamano)
            .Take(tamano)
            .Select(a => new
            {
                Articulo = a,
                Marca = a.Marca != null ? a.Marca.Nombre : null,
                Rubro = a.Rubro != null ? a.Rubro.Nombre : null,
            })
            .ToListAsync(ct);

        var tabla = await precios.ObtenerAsync(ct);
        var items = filas.Select(f => new ArticuloResumenDto(
                f.Articulo.Id,
                f.Articulo.Codigo,
                f.Articulo.Descripcion,
                f.Marca,
                f.Rubro,
                f.Articulo.MonedaCosto.ToString(),
                f.Articulo.Costo,
                Precios(f.Articulo, tabla),
                f.Articulo.Activo,
                f.Articulo.PublicarWeb,
                f.Articulo.PermiteStockNegativo))
            .ToList();
        return new PaginaDto<ArticuloResumenDto>(items, total, pagina, tamano);
    }

    public async Task<ArticuloDto?> ObtenerAsync(Guid id, CancellationToken ct = default)
    {
        var articulo = await contexto.Articulos.AsNoTracking().FirstOrDefaultAsync(a => a.Id == id, ct);
        return articulo is null ? null : ADto(articulo, await precios.ObtenerAsync(ct));
    }

    public async Task<ArticuloDto?> ObtenerPorCodigoAsync(int codigo, CancellationToken ct = default)
    {
        var articulo = await contexto.Articulos.AsNoTracking().FirstOrDefaultAsync(a => a.Codigo == codigo, ct);
        return articulo is null ? null : ADto(articulo, await precios.ObtenerAsync(ct));
    }

    public async Task<Resultado<ArticuloDto>> CrearAsync(GuardarArticuloDto datos)
    {
        var error = await ValidarAsync(datos, idActual: null);
        if (error is not null)
        {
            return error;
        }

        if (datos.Codigo is { } pedido)
        {
            if (pedido <= 0)
            {
                return Resultado<ArticuloDto>.Invalido("codigo", "El código tiene que ser un número mayor a cero.");
            }

            if (await contexto.Articulos.AnyAsync(a => a.Codigo == pedido))
            {
                return Resultado<ArticuloDto>.Invalido("codigo", $"Ya existe un artículo con el código {pedido}.");
            }
        }

        // Si dos usuarios crean a la vez, uno choca con el índice único y se reintenta con el número siguiente.
        for (var intento = 0; ; intento++)
        {
            var articulo = new Articulo { Descripcion = "" };
            Aplicar(articulo, datos, nuevo: true);
            articulo.Codigo = datos.Codigo ?? (await contexto.Articulos.MaxAsync(a => (int?)a.Codigo) ?? 0) + 1;
            contexto.Articulos.Add(articulo);
            try
            {
                await contexto.SaveChangesAsync();
                return Resultado<ArticuloDto>.Ok(ADto(articulo, await precios.ObtenerAsync()));
            }
            catch (DbUpdateException e) when (datos.Codigo is null && intento < 3
                && e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                // Se descartan el artículo y el registro de auditoría que había preparado el interceptor.
                foreach (var pendiente in contexto.ChangeTracker.Entries().Where(x => x.State == EntityState.Added).ToList())
                {
                    pendiente.State = EntityState.Detached;
                }
            }
        }
    }

    public async Task<Resultado<ArticuloDto>> EditarAsync(Guid id, GuardarArticuloDto datos)
    {
        var articulo = await contexto.Articulos.FirstOrDefaultAsync(a => a.Id == id);
        if (articulo is null)
        {
            return Resultado<ArticuloDto>.NoEncontrado();
        }

        var error = await ValidarAsync(datos, id);
        if (error is not null)
        {
            return error;
        }

        if (datos.Codigo is { } codigo && codigo != articulo.Codigo)
        {
            return Resultado<ArticuloDto>.Invalido("codigo", "El código de un artículo no se cambia.");
        }

        Aplicar(articulo, datos, nuevo: false);
        await contexto.SaveChangesAsync();
        return Resultado<ArticuloDto>.Ok(ADto(articulo, await precios.ObtenerAsync()));
    }

    public async Task<Resultado<ArticuloDto>> CambiarActivoAsync(Guid id, bool activo)
    {
        var articulo = await contexto.Articulos.FirstOrDefaultAsync(a => a.Id == id);
        if (articulo is null)
        {
            return Resultado<ArticuloDto>.NoEncontrado();
        }

        if (activo)
        {
            articulo.Reactivar();
        }
        else
        {
            articulo.DarDeBaja();
        }

        await contexto.SaveChangesAsync();
        return Resultado<ArticuloDto>.Ok(ADto(articulo, await precios.ObtenerAsync()));
    }

    private async Task<Resultado<ArticuloDto>?> ValidarAsync(GuardarArticuloDto d, Guid? idActual)
    {
        if (string.IsNullOrWhiteSpace(d.Descripcion) || d.Descripcion.Trim().Length > 200)
        {
            return Resultado<ArticuloDto>.Invalido("descripcion", "La descripción es obligatoria (hasta 200 caracteres).");
        }

        if (!EsNombreDe<Moneda>(d.MonedaCosto))
        {
            return Resultado<ArticuloDto>.Invalido("monedaCosto", "La moneda del costo tiene que ser Pesos o Dolares.");
        }

        if (!EsNombreDe<AlicuotaIva>(d.AlicuotaIva))
        {
            return Resultado<ArticuloDto>.Invalido("alicuotaIva", "La alícuota de IVA tiene que ser General, Reducida o Exento.");
        }

        if (d.Costo < 0)
        {
            return Resultado<ArticuloDto>.Invalido("costo", "El costo no puede ser negativo.");
        }

        if (d.MargenPublico is < -100 or > 10_000)
        {
            return Resultado<ArticuloDto>.Invalido("margenPublico", "El porcentaje tiene que estar entre -100 % y 10.000 %.");
        }

        if (d.MargenMayorista is < -100 or > 10_000)
        {
            return Resultado<ArticuloDto>.Invalido("margenMayorista", "El porcentaje tiene que estar entre -100 % y 10.000 %.");
        }

        if (d.DescripcionWeb?.Trim().Length > 4000)
        {
            return Resultado<ArticuloDto>.Invalido("descripcionWeb", "La descripción para la web admite hasta 4.000 caracteres.");
        }

        if (d.StockMinimo < 0)
        {
            return Resultado<ArticuloDto>.Invalido("stockMinimo", "El stock mínimo no puede ser negativo.");
        }

        if (d.RubroId is { } r && !await contexto.Rubros.AnyAsync(x => x.Id == r))
        {
            return Resultado<ArticuloDto>.Invalido("rubroId", "El rubro no existe.");
        }

        if (d.FamiliaId is { } f && !await contexto.Familias.AnyAsync(x => x.Id == f))
        {
            return Resultado<ArticuloDto>.Invalido("familiaId", "La familia no existe.");
        }

        if (d.MarcaId is { } m && !await contexto.Marcas.AnyAsync(x => x.Id == m))
        {
            return Resultado<ArticuloDto>.Invalido("marcaId", "La marca no existe.");
        }

        var barras = d.CodigoBarras?.Trim();
        if (!string.IsNullOrEmpty(barras)
            && await contexto.Articulos.AnyAsync(a => a.CodigoBarras == barras && a.Id != idActual))
        {
            return Resultado<ArticuloDto>.Invalido("codigoBarras", $"El código de barras {barras} ya lo tiene otro artículo.");
        }

        return null;
    }

    private static void Aplicar(Articulo a, GuardarArticuloDto d, bool nuevo)
    {
        a.Descripcion = d.Descripcion.Trim();
        a.RubroId = d.RubroId;
        a.FamiliaId = d.FamiliaId;
        a.MarcaId = d.MarcaId;
        var moneda = Enum.Parse<Moneda>(d.MonedaCosto);
        if (nuevo || a.Costo != d.Costo || a.MonedaCosto != moneda)
        {
            a.MarcarCambioDeCosto(DateTimeOffset.UtcNow);
        }

        a.MonedaCosto = moneda;
        a.Costo = d.Costo;
        a.MargenPublico = d.MargenPublico;
        a.MargenMayorista = d.MargenMayorista;
        a.AlicuotaIva = Enum.Parse<AlicuotaIva>(d.AlicuotaIva);
        a.CodigoBarras = string.IsNullOrWhiteSpace(d.CodigoBarras) ? null : d.CodigoBarras.Trim();
        a.Aplicaciones = string.IsNullOrWhiteSpace(d.Aplicaciones) ? null : d.Aplicaciones.Trim();
        a.StockMinimo = d.StockMinimo;
        a.Observaciones = string.IsNullOrWhiteSpace(d.Observaciones) ? null : d.Observaciones.Trim();
        a.PermiteStockNegativo = d.PermiteStockNegativo;
        a.PublicarWeb = d.PublicarWeb;
        a.DestacadoWeb = d.DestacadoWeb;
        a.DescripcionWeb = string.IsNullOrWhiteSpace(d.DescripcionWeb) ? null : d.DescripcionWeb.Trim();

        var alternativos = (d.CodigosAlternativos ?? [])
            .Select(c => c.Trim()).Where(c => c.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        // Se reemplaza la lista solo si cambió, para que la auditoría no registre cambios que no hubo.
        if (!alternativos.SequenceEqual(a.CodigosAlternativos))
        {
            a.CodigosAlternativos = alternativos;
        }
    }

    public static PreciosDto Precios(Articulo a, TablaPrecios tabla) => new(
        tabla.Margen(a, ListaPrecio.Publico),
        tabla.PrecioNeto(a, ListaPrecio.Publico),
        tabla.PrecioFinal(a, ListaPrecio.Publico),
        tabla.Margen(a, ListaPrecio.Mayorista),
        tabla.PrecioNeto(a, ListaPrecio.Mayorista),
        tabla.PrecioFinal(a, ListaPrecio.Mayorista));

    private static ArticuloDto ADto(Articulo a, TablaPrecios tabla) => new(
        a.Id, a.Codigo, a.Descripcion, a.RubroId, a.FamiliaId, a.MarcaId,
        a.MonedaCosto.ToString(), a.Costo, a.MargenPublico, a.MargenMayorista, a.AlicuotaIva.ToString(),
        a.CodigoBarras, a.CodigosAlternativos, a.Aplicaciones, a.StockMinimo, a.Observaciones, a.Activo,
        Precios(a, tabla), tabla.CotizacionDolar == 0 ? null : tabla.CotizacionDolar,
        a.CreadoEn, a.CostoModificadoEn, a.PermiteStockNegativo, a.PublicarWeb, a.DestacadoWeb, a.DescripcionWeb);

    /// <summary>Solo acepta el nombre exacto: Enum.TryParse aceptaría también números como "27".</summary>
    private static bool EsNombreDe<T>(string? valor) where T : struct, Enum => Enum.GetNames<T>().Contains(valor);

    private static string[] Palabras(string? texto) =>
        texto?.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];

    /// <summary>Para que "%" o "_" escritos por el usuario se busquen tal cual.</summary>
    private static string EscaparLike(string texto) =>
        texto.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");
}
