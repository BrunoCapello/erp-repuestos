using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Infrastructure.Ventas;
using Microsoft.EntityFrameworkCore;

namespace ErpRepuestos.Infrastructure.Articulos;

/// <summary>
/// La búsqueda de artículos de todo el sistema: un solo texto que puede ser el código propio, el código de origen (el que
/// le da el proveedor) o palabras de la descripción. También encuentra por código de barras y por código alternativo.
/// </summary>
internal static class BuscadorArticulos
{
    private const int MaximoPalabras = 8;

    /// <summary>
    /// Para cargar un artículo. Manda el código: si el texto es exactamente un código, vienen solo esos, primero el propio.
    /// El mismo número puede ser el código de un artículo y el de origen de otro: ahí vienen los dos y elige la persona.
    /// Si no es ningún código, los que tienen todas las palabras en la descripción; y si tampoco, los que tienen el texto
    /// como parte del código de origen.
    /// </summary>
    /// <param name="proveedorId">En una compra: los códigos de origen son los de ese proveedor.</param>
    public static async Task<(bool PorCodigo, List<Articulo> Articulos)> BuscarAsync(
        this IQueryable<Articulo> articulos, string? texto, Guid? proveedorId, int maximo, CancellationToken ct)
    {
        var limpio = Limpiar(texto);
        if (limpio.Length == 0)
        {
            return (false, []);
        }

        var numero = await NumeroSiHaceFaltaAsync(articulos, limpio, ct);
        var porCodigo = await Ordenar(articulos.Where(PorCodigo(limpio, numero, proveedorId)), limpio, numero, proveedorId).Take(maximo).ToListAsync(ct);
        if (porCodigo.Count > 0)
        {
            return (true, porCodigo);
        }

        var empieza = Busqueda.Escapar(limpio) + "%";
        var porDescripcion = await PorDescripcion(articulos, limpio)
            .OrderBy(a => EF.Functions.ILike(a.Descripcion, empieza, "\\") ? 0 : 1).ThenBy(a => a.Descripcion).ThenBy(a => a.CodigoNumero)
            .Take(maximo).ToListAsync(ct);
        return (false, porDescripcion.Count > 0 ? porDescripcion
            : await PorParteDelOrigen(articulos, limpio, proveedorId).OrderBy(a => a.Descripcion).ThenBy(a => a.CodigoNumero).Take(maximo).ToListAsync(ct));
    }

    /// <summary>
    /// Para las pantallas que listan: junta los que coinciden por código y por descripción. Se llama con los otros filtros ya
    /// puestos y se ordena con <see cref="OrdenBusqueda"/>.
    /// </summary>
    public static async Task<(IQueryable<Articulo> Consulta, OrdenBusqueda Orden)> FiltrarPorTextoAsync(
        this IQueryable<Articulo> articulos, string? texto, Guid? proveedorId, CancellationToken ct)
    {
        var limpio = Limpiar(texto);
        if (limpio.Length == 0)
        {
            return (articulos, new OrdenBusqueda("", null, null));
        }

        var numero = await NumeroSiHaceFaltaAsync(articulos, limpio, ct);
        var codigos = articulos.Where(PorCodigo(limpio, numero, proveedorId)).Select(a => a.Id);
        var descripciones = PorDescripcion(articulos, limpio).Select(a => a.Id);
        var juntos = articulos.Where(a => codigos.Contains(a.Id) || descripciones.Contains(a.Id));
        return (await juntos.AnyAsync(ct) ? juntos : PorParteDelOrigen(articulos, limpio, proveedorId), new OrdenBusqueda(limpio, numero, proveedorId));
    }

    /// <summary>Qué proveedor mostrar en el resultado: el del código buscado o, si no se buscó por uno, el del último ingreso.</summary>
    public static ArticuloProveedorDto? DelTexto(this IEnumerable<ArticuloProveedorDto> proveedores, string? texto, Guid? proveedorId = null)
    {
        var limpio = Limpiar(texto);
        var posibles = proveedores.Where(p => proveedorId is null || p.ProveedorId == proveedorId).ToList();
        return limpio.Length == 0 ? posibles.FirstOrDefault()
            : posibles.FirstOrDefault(p => string.Equals(p.CodigoArticulo?.Trim(), limpio, StringComparison.OrdinalIgnoreCase))
                ?? posibles.FirstOrDefault(p => p.CodigoArticulo?.Contains(limpio, StringComparison.OrdinalIgnoreCase) == true)
                ?? posibles.FirstOrDefault();
    }

    private static string Limpiar(string? texto) => (texto ?? "").Trim();

    /// <summary>Se escribió "123" y el código es "0123": vale como número, pero solo si no hay ninguno escrito igual.</summary>
    private static async Task<long?> NumeroSiHaceFaltaAsync(IQueryable<Articulo> articulos, string texto, CancellationToken ct) =>
        Articulo.CodigoValido(texto) && long.TryParse(texto, out var numero) && !await articulos.AnyAsync(a => a.Codigo == texto, ct) ? numero : null;

    private static System.Linq.Expressions.Expression<Func<Articulo, bool>> PorCodigo(string texto, long? numero, Guid? proveedorId)
    {
        var minusculas = texto.ToLowerInvariant();
        return a => a.Codigo == texto || a.CodigoNumero == numero || a.CodigoBarras == texto || a.CodigosAlternativos.Contains(texto)
            || a.Proveedores.Any(p => p.CodigoArticulo != null && p.CodigoArticulo.Trim().ToLower() == minusculas
                && (proveedorId == null || p.ProveedorId == proveedorId));
    }

    private static IOrderedQueryable<Articulo> Ordenar(IQueryable<Articulo> articulos, string texto, long? numero, Guid? proveedorId) =>
        new OrdenBusqueda(texto, numero, proveedorId).Aplicar(articulos).ThenBy(a => a.Descripcion).ThenBy(a => a.CodigoNumero);

    /// <summary>Todas las palabras, en cualquier orden. "%" vale como separador, como en el sistema anterior.</summary>
    private static IQueryable<Articulo> PorDescripcion(IQueryable<Articulo> articulos, string texto)
    {
        var palabras = texto.Split([' ', '%'], StringSplitOptions.RemoveEmptyEntries).Distinct().Take(MaximoPalabras).ToList();
        if (palabras.Count == 0)
        {
            return articulos.Where(a => false);
        }

        foreach (var palabra in palabras)
        {
            var patron = Busqueda.Contiene(palabra);
            articulos = articulos.Where(a => EF.Functions.ILike(a.Descripcion, patron, "\\"));
        }

        return articulos;
    }

    private static IQueryable<Articulo> PorParteDelOrigen(IQueryable<Articulo> articulos, string texto, Guid? proveedorId)
    {
        var patron = Busqueda.Contiene(texto);
        return articulos.Where(a => a.Proveedores.Any(p => p.CodigoArticulo != null && EF.Functions.ILike(p.CodigoArticulo, patron, "\\")
            && (proveedorId == null || p.ProveedorId == proveedorId)));
    }
}

/// <summary>Primero el código propio, después el de origen (o de barras, o alternativo) y al final la descripción.</summary>
internal sealed record OrdenBusqueda(string Texto, long? Numero, Guid? ProveedorId)
{
    public IOrderedQueryable<Articulo> Aplicar(IQueryable<Articulo> articulos)
    {
        var (texto, numero, proveedorId) = this;
        if (texto.Length == 0)
        {
            return articulos.OrderBy(a => 0);
        }

        var minusculas = texto.ToLowerInvariant();
        return articulos.OrderBy(a => a.Codigo == texto || a.CodigoNumero == numero ? 0
            : a.CodigoBarras == texto || a.CodigosAlternativos.Contains(texto)
                || a.Proveedores.Any(p => p.CodigoArticulo != null && p.CodigoArticulo.Trim().ToLower() == minusculas
                    && (proveedorId == null || p.ProveedorId == proveedorId)) ? 1
            : 2);
    }
}
