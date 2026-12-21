using System.Globalization;
using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Domain.Inventario;
using ErpRepuestos.Infrastructure.Auditoria;
using ErpRepuestos.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace ErpRepuestos.Infrastructure.Migracion;

/// <summary>Un artículo tal como viene del sistema anterior, ya pasado a nuestros tipos.</summary>
/// <param name="MargenPublico">% sobre el costo de la lista pública en el sistema anterior.</param>
/// <param name="Stock">Stock actual (todo en el depósito central).</param>
/// <param name="CodigoOriginal">El código tal como estaba escrito (ej. "09940"), para distinguir "09940" de "9940".</param>
public sealed record ArticuloOrigen(
    int Codigo,
    string Descripcion,
    string? Rubro,
    string? Marca,
    Moneda Moneda,
    decimal Costo,
    decimal? MargenPublico,
    decimal? MargenMayorista,
    bool Activo,
    bool PermiteStockNegativo,
    decimal StockMinimo,
    decimal Stock,
    string? CodigoOriginal = null);

public sealed record DatosOrigen(IReadOnlyList<ArticuloOrigen> Articulos, decimal? CotizacionDolar);

/// <param name="UsarMargenesDeOrigen">Si cada artículo conserva su % del sistema anterior como margen propio; si no, mandan los tramos.</param>
/// <param name="Simular">Hace todo y al final lo deshace: sirve para ver el informe sin cambiar la base.</param>
public sealed record OpcionesMigracion(bool UsarMargenesDeOrigen = true, bool Simular = false);

public sealed record InformeMigracion(
    int ArticulosNuevos,
    int ArticulosActualizados,
    int ArticulosSinCambios,
    int RubrosNuevos,
    int MarcasNuevas,
    int AjustesDeStock,
    bool CotizacionCargada,
    IReadOnlyList<string> Avisos,
    bool Simulado);

/// <summary>
/// Pasa los artículos del sistema anterior a esta base. Se puede correr varias veces: los artículos se buscan por código
/// y se actualizan; el stock solo se toca si es distinto, con un movimiento "Saldo inicial". Todo va en una transacción:
/// o entra todo o nada.
/// </summary>
public sealed class ServicioMigracion(ErpDbContext contexto, IUsuarioActual usuario, TimeProvider reloj)
{
    public const int LargoDescripcion = 200;

    public async Task<InformeMigracion> ImportarAsync(DatosOrigen origen, OpcionesMigracion opciones, CancellationToken ct = default)
    {
        var avisos = new List<string>();
        await using var transaccion = await contexto.Database.BeginTransactionAsync(ct);

        var (rubros, rubrosNuevos) = await ClasificacionesAsync(contexto.Rubros, origen.Articulos.Select(a => a.Rubro), n => new Rubro { Nombre = n }, ct);
        var (marcas, marcasNuevas) = await ClasificacionesAsync(contexto.Marcas, origen.Articulos.Select(a => a.Marca), n => new Marca { Nombre = n }, ct);

        var cotizacionCargada = false;
        if (origen.CotizacionDolar is > 0 and var valor && !await contexto.CotizacionesDolar.AnyAsync(ct))
        {
            contexto.CotizacionesDolar.Add(new CotizacionDolar { Fecha = reloj.GetUtcNow(), Valor = Math.Round(valor, 4), Usuario = usuario.Nombre });
            cotizacionCargada = true;
        }

        var existentes = await contexto.Articulos.ToDictionaryAsync(a => a.Codigo, ct);
        int nuevos = 0, actualizados = 0, iguales = 0;
        var articulos = new List<(Articulo Articulo, ArticuloOrigen Origen)>();
        foreach (var o in Ordenar(origen.Articulos, existentes, avisos))
        {
            if (o.Codigo <= 0)
            {
                avisos.Add($"Se salteó \"{o.Descripcion.Trim()}\": el código \"{o.CodigoOriginal}\" no es un número válido.");
                continue;
            }

            var descripcion = Limpiar(o.Descripcion);
            if (descripcion.Length == 0)
            {
                avisos.Add($"El artículo {o.Codigo} no tiene descripción: se cargó como \"Sin descripción\".");
                descripcion = "Sin descripción";
            }
            else if (descripcion.Length > LargoDescripcion)
            {
                avisos.Add($"La descripción del artículo {o.Codigo} se recortó a {LargoDescripcion} letras.");
                descripcion = descripcion[..LargoDescripcion];
            }

            var nuevo = !existentes.TryGetValue(o.Codigo, out var articulo);
            articulo ??= new Articulo { Codigo = o.Codigo, Descripcion = descripcion };
            if (nuevo)
            {
                existentes[o.Codigo] = articulo;
            }

            if (o.CodigoOriginal is { } original && original != o.Codigo.ToString(CultureInfo.InvariantCulture)
                && !articulo.CodigosAlternativos.Contains(original))
            {
                articulo.CodigosAlternativos = [.. articulo.CodigosAlternativos, original];
            }
            var costo = Math.Round(Math.Max(o.Costo, 0), 4, MidpointRounding.AwayFromZero);
            if (o.Costo < 0)
            {
                avisos.Add($"El artículo {o.Codigo} tenía costo negativo: quedó en cero.");
            }

            var antes = nuevo ? null : Huella(articulo);
            articulo.Descripcion = descripcion;
            articulo.RubroId = Id(rubros, o.Rubro);
            articulo.MarcaId = Id(marcas, o.Marca);
            if (nuevo || articulo.MonedaCosto != o.Moneda || articulo.Costo != costo)
            {
                articulo.MarcarCambioDeCosto(reloj.GetUtcNow());
            }

            articulo.MonedaCosto = o.Moneda;
            articulo.Costo = costo;
            articulo.MargenPublico = opciones.UsarMargenesDeOrigen ? Margen(o.MargenPublico) : null;
            articulo.MargenMayorista = opciones.UsarMargenesDeOrigen ? Margen(o.MargenMayorista) : null;
            articulo.PermiteStockNegativo = o.PermiteStockNegativo;
            articulo.StockMinimo = Math.Round(Math.Max(o.StockMinimo, 0), 3);
            if (o.Activo)
            {
                articulo.Reactivar();
            }
            else
            {
                articulo.DarDeBaja();
            }

            if (nuevo)
            {
                contexto.Articulos.Add(articulo);
                nuevos++;
            }
            else if (!Equals(antes, Huella(articulo)))
            {
                actualizados++;
            }
            else
            {
                iguales++;
            }

            articulos.Add((articulo, o));
        }

        await contexto.SaveChangesAsync(ct);
        var ajustes = await StockAsync(articulos, ct);
        await contexto.SaveChangesAsync(ct);

        if (opciones.Simular)
        {
            await transaccion.RollbackAsync(ct);
        }
        else
        {
            await transaccion.CommitAsync(ct);
        }

        contexto.ChangeTracker.Clear();
        return new InformeMigracion(nuevos, actualizados, iguales, rubrosNuevos, marcasNuevas, ajustes, cotizacionCargada, avisos, opciones.Simular);
    }

    /// <summary>Deja el stock del depósito central igual al del origen, con un movimiento por cada diferencia.</summary>
    private async Task<int> StockAsync(List<(Articulo Articulo, ArticuloOrigen Origen)> articulos, CancellationToken ct)
    {
        var deposito = await contexto.Depositos.FirstOrDefaultAsync(d => d.Nombre == InicializadorDatos.DepositoCentral, ct)
            ?? await contexto.Depositos.OrderBy(d => d.Nombre).FirstAsync(d => d.Activo, ct);
        var actuales = await contexto.Stock.Where(s => s.DepositoId == deposito.Id).ToDictionaryAsync(s => s.ArticuloId, ct);
        var hoy = DateOnly.FromDateTime(reloj.GetLocalNow().DateTime);
        var ajustes = 0;
        foreach (var (articulo, o) in articulos)
        {
            var objetivo = Math.Round(o.Stock, 3, MidpointRounding.AwayFromZero);
            actuales.TryGetValue(articulo.Id, out var fila);
            var anterior = fila?.Cantidad ?? 0;
            if (anterior == objetivo)
            {
                continue;
            }

            if (fila is null)
            {
                fila = new StockDeposito { ArticuloId = articulo.Id, DepositoId = deposito.Id };
                contexto.Stock.Add(fila);
            }

            fila.Cantidad = objetivo;
            contexto.MovimientosStock.Add(new MovimientoStock
            {
                ArticuloId = articulo.Id,
                DepositoId = deposito.Id,
                Fecha = hoy,
                RegistradoEn = reloj.GetUtcNow(),
                Usuario = usuario.Nombre,
                Tipo = TipoMovimientoStock.Conteo,
                Motivo = MotivoMovimientoStock.SaldoInicial,
                Cantidad = objetivo - anterior,
                StockAnterior = anterior,
                StockNuevo = objetivo,
                Observaciones = "Stock traído del sistema anterior",
            });
            ajustes++;
        }

        return ajustes;
    }

    /// <summary>
    /// Resuelve los códigos que en el origen se repiten como número ("09940" y "9940"): el que está escrito sin ceros
    /// conserva el número y el otro recibe el siguiente libre, con el código original como alternativo para encontrarlo.
    /// Al volver a importar, se lo reconoce por ese código alternativo y mantiene el número que se le dio.
    /// </summary>
    private static IEnumerable<ArticuloOrigen> Ordenar(IReadOnlyList<ArticuloOrigen> todos, Dictionary<int, Articulo> existentes, List<string> avisos)
    {
        var porAlternativo = existentes.Values
            .SelectMany(a => a.CodigosAlternativos.Select(alt => (alt, a.Codigo)))
            .GroupBy(x => x.alt).ToDictionary(g => g.Key, g => g.First().Codigo);
        var proximo = Math.Max(existentes.Keys.DefaultIfEmpty(0).Max(), todos.Select(a => a.Codigo).DefaultIfEmpty(0).Max()) + 1;
        foreach (var grupo in todos.GroupBy(a => a.Codigo))
        {
            var lista = grupo
                .OrderBy(a => a.CodigoOriginal == grupo.Key.ToString(CultureInfo.InvariantCulture) ? 0 : 1)
                .ThenBy(a => a.CodigoOriginal, StringComparer.Ordinal)
                .ToList();
            yield return lista[0];
            foreach (var otro in lista.Skip(1))
            {
                var original = otro.CodigoOriginal ?? otro.Codigo.ToString(CultureInfo.InvariantCulture);
                var codigo = porAlternativo.TryGetValue(original, out var anterior) ? anterior : proximo++;
                avisos.Add($"El código {original} ({otro.Descripcion.Trim()}) choca con {lista[0].CodigoOriginal ?? grupo.Key.ToString(CultureInfo.InvariantCulture)}: quedó como {codigo}, y \"{original}\" como código alternativo.");
                yield return otro with { Codigo = codigo, CodigoOriginal = original };
            }
        }
    }

    private static async Task<(Dictionary<string, Guid> PorNombre, int Nuevas)> ClasificacionesAsync<T>(
        DbSet<T> tabla, IEnumerable<string?> nombres, Func<string, T> crear, CancellationToken ct)
        where T : class, IClasificacion
    {
        var porNombre = (await tabla.ToListAsync(ct)).ToDictionary(c => c.Nombre.ToUpperInvariant(), c => c.Id);
        var nuevas = 0;
        foreach (var nombre in nombres.Select(n => Limpiar(n)).Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var clave = nombre.ToUpperInvariant();
            if (!porNombre.ContainsKey(clave))
            {
                var nueva = crear(nombre.Length > 100 ? nombre[..100] : nombre);
                tabla.Add(nueva);
                porNombre[clave] = nueva.Id;
                nuevas++;
            }
        }

        return (porNombre, nuevas);
    }

    private static Guid? Id(Dictionary<string, Guid> porNombre, string? nombre) =>
        Limpiar(nombre) is { Length: > 0 } n && porNombre.TryGetValue(n.ToUpperInvariant(), out var id) ? id : null;

    /// <summary>Los márgenes fuera de rango (por ejemplo -100 %) no se usan: manda la tabla.</summary>
    private static decimal? Margen(decimal? margen) =>
        margen is { } m && m > -100 && m < 100_000 ? Math.Round(m, 4, MidpointRounding.AwayFromZero) : null;

    private static string Limpiar(string? texto) => string.Join(' ', (texto ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Los datos que trae la migración, para saber si un artículo cambió (los decimales se comparan por valor, no por cantidad de ceros).</summary>
    private static object Huella(Articulo a) =>
        (a.Descripcion, a.RubroId, a.MarcaId, a.MonedaCosto, a.Costo, a.MargenPublico, a.MargenMayorista, a.PermiteStockNegativo, a.StockMinimo, a.Activo,
            string.Join('|', a.CodigosAlternativos));
}
