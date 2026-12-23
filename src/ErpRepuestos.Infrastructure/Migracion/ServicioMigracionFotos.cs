using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Infrastructure.Articulos;
using ErpRepuestos.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace ErpRepuestos.Infrastructure.Migracion;

/// <param name="Ruta">Dónde estaba el archivo en el sistema anterior. Solo se usa el nombre: la carpeta puede haber cambiado.</param>
public sealed record FotoOrigen(string Codigo, string Ruta);

/// <param name="PorNombre">
/// También las fotos que el sistema anterior no tiene enlazadas, si el nombre del archivo empieza con el código ("2832 Bujia.jpg").
/// </param>
public sealed record OpcionesFotos(bool PorNombre, bool Simular);

/// <param name="Archivo">Ruta completa en la carpeta de fotos.</param>
/// <param name="Enlazada">false: se dedujo por el nombre del archivo.</param>
public sealed record FotoElegida(string Codigo, string Descripcion, string Archivo, bool Enlazada);

/// <param name="Archivos">Imágenes que hay en la carpeta.</param>
/// <param name="Elegidas">Las que se cargaron (o se cargarían).</param>
/// <param name="YaTenian">Artículos que ya tienen foto en el ERP: no se tocan.</param>
/// <param name="NoEncontradas">Enlazadas en el sistema anterior, pero sin el archivo en la carpeta.</param>
/// <param name="Fallidas">No se pudieron leer.</param>
public sealed record InformeFotos(bool Simulado, int Archivos, IReadOnlyList<FotoElegida> Elegidas, int YaTenian, IReadOnlyList<FotoOrigen> NoEncontradas,
    IReadOnlyList<FotoElegida> Fallidas);

/// <summary>
/// Carga las fotos de los artículos desde una carpeta de la PC o de la red. De todo lo que haya en la carpeta solo usa las que son
/// de algún artículo, y a la carpeta no le cambia nada. Se puede repetir: sigue con los que falten.
/// </summary>
public sealed class ServicioMigracionFotos(ErpDbContext contexto, ServicioArticulos articulos)
{
    private static readonly string[] Extensiones = [".jpg", ".jpeg", ".png", ".bmp", ".gif", ".webp"];

    /// <param name="preparar">Achica la imagen; null si no se puede leer.</param>
    /// <param name="avance">Cuántas van y cuántas son.</param>
    public async Task<InformeFotos> ImportarAsync(string carpeta, IReadOnlyList<FotoOrigen> enlazadas, OpcionesFotos opciones,
        Func<byte[], byte[]?> preparar, Action<int, int>? avance = null, CancellationToken ct = default)
    {
        var archivos = Directory.EnumerateFiles(carpeta, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true })
            .Where(a => Extensiones.Contains(Path.GetExtension(a), StringComparer.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase).ToList();
        var porArchivo = archivos.GroupBy(a => Path.GetFileName(a), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var destinos = await contexto.Articulos.AsNoTracking().Select(a => new { a.Id, a.Codigo, a.Descripcion, ConFoto = a.FotoCargadaEn != null })
            .ToDictionaryAsync(a => a.Codigo, ct);

        var elegidas = new Dictionary<string, FotoElegida>();
        var noEncontradas = new List<FotoOrigen>();
        var yaTenian = new HashSet<string>();
        var usados = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var foto in enlazadas)
        {
            var nombre = NombreDe(foto.Ruta);
            usados.Add(nombre);
            if (!destinos.TryGetValue(foto.Codigo, out var articulo))
            {
                continue;
            }

            if (articulo.ConFoto)
            {
                yaTenian.Add(articulo.Codigo);
            }
            else if (porArchivo.TryGetValue(nombre, out var archivo))
            {
                elegidas.TryAdd(articulo.Codigo, new FotoElegida(articulo.Codigo, articulo.Descripcion, archivo, Enlazada: true));
            }
            else
            {
                noEncontradas.Add(foto);
            }
        }

        if (opciones.PorNombre)
        {
            // Un archivo enlazado a un artículo no se le da a otro, aunque el nombre empiece con su código.
            foreach (var archivo in archivos.Where(a => !usados.Contains(Path.GetFileName(a))))
            {
                if (!destinos.TryGetValue(CodigoDe(archivo), out var articulo))
                {
                    continue;
                }

                if (articulo.ConFoto)
                {
                    yaTenian.Add(articulo.Codigo);
                }
                else
                {
                    elegidas.TryAdd(articulo.Codigo, new FotoElegida(articulo.Codigo, articulo.Descripcion, archivo, Enlazada: false));
                }
            }
        }

        var fallidas = new List<FotoElegida>();
        if (!opciones.Simular)
        {
            var van = 0;
            foreach (var elegida in elegidas.Values)
            {
                if (!await CargarAsync(destinos[elegida.Codigo].Id, elegida.Archivo, preparar, ct))
                {
                    fallidas.Add(elegida);
                }

                avance?.Invoke(++van, elegidas.Count);
            }
        }

        return new InformeFotos(opciones.Simular, archivos.Count, elegidas.Values.Except(fallidas).ToList(), yaTenian.Count, noEncontradas, fallidas);
    }

    private async Task<bool> CargarAsync(Guid articulo, string archivo, Func<byte[], byte[]?> preparar, CancellationToken ct)
    {
        byte[]? datos;
        try
        {
            datos = preparar(await File.ReadAllBytesAsync(archivo, ct));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }

        if (datos is null)
        {
            return false;
        }

        var resultado = await articulos.GuardarFotoAsync(articulo, new FotoArticuloDto(datos), ct);
        contexto.ChangeTracker.Clear(); // son miles: las ya guardadas no quedan en memoria
        return resultado.Correcto;
    }

    /// <summary>El nombre del archivo en una ruta de Windows, aunque el importador corra en otro sistema.</summary>
    private static string NombreDe(string ruta) => ruta[(ruta.LastIndexOfAny(['\\', '/']) + 1)..].Trim();

    /// <summary>Lo que hay antes del primer espacio, guion, guion bajo o paréntesis: "2832 - Bujia.jpg" → "2832".</summary>
    private static string CodigoDe(string archivo) => Path.GetFileNameWithoutExtension(archivo).Trim().Split([' ', '-', '_', '('], 2)[0];
}
