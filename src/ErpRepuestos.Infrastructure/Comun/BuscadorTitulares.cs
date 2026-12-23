using ErpRepuestos.Domain.Comun;
using ErpRepuestos.Infrastructure.Ventas;
using Microsoft.EntityFrameworkCore;

namespace ErpRepuestos.Infrastructure.Comun;

/// <summary>
/// La búsqueda de clientes y de proveedores de todo el sistema: un solo texto que puede ser el código, el CUIT o palabras de
/// la razón social o del nombre de fantasía.
/// </summary>
internal static class BuscadorTitulares
{
    private const int LargoCuit = 11;

    /// <summary>
    /// Manda el código: si el texto es exactamente uno, viene solo ese. El CUIT se busca con sus 11 números (con o sin guiones),
    /// nunca por una parte, para que un código no traiga a todos los que lo tienen adentro del CUIT. Lo demás son palabras del
    /// nombre, en cualquier orden.
    /// </summary>
    public static async Task<IQueryable<T>> FiltrarPorTextoAsync<T>(this IQueryable<T> titulares, string? texto, CancellationToken ct)
        where T : class, ITitular
    {
        var limpio = (texto ?? "").Trim();
        if (limpio.Length == 0)
        {
            return titulares;
        }

        if (CodigoVisible.Valido(limpio))
        {
            var iguales = titulares.Where(t => t.Codigo == limpio);
            if (await iguales.AnyAsync(ct))
            {
                return iguales;
            }

            // Se escribió "944" y el código es "0944".
            var numero = CodigoVisible.Numero(limpio);
            var mismoNumero = titulares.Where(t => t.CodigoNumero == numero);
            if (await mismoNumero.AnyAsync(ct))
            {
                return mismoNumero;
            }
        }

        if (ComoCuit(limpio) is { } cuit)
        {
            return titulares.Where(t => t.Cuit == cuit);
        }

        foreach (var palabra in limpio.Split([' ', '%'], StringSplitOptions.RemoveEmptyEntries).Distinct())
        {
            var patron = Busqueda.Contiene(palabra);
            titulares = titulares.Where(t => EF.Functions.ILike(t.RazonSocial, patron, "\\")
                || (t.NombreFantasia != null && EF.Functions.ILike(t.NombreFantasia, patron, "\\")));
        }

        return titulares;
    }

    /// <summary>Los que coinciden, para filtrar comprobantes, pagos o cheques por su cliente o proveedor.</summary>
    public static async Task<IQueryable<Guid>> IdsPorTextoAsync<T>(this IQueryable<T> titulares, string texto, CancellationToken ct)
        where T : class, ITitular => (await titulares.FiltrarPorTextoAsync(texto, ct)).Select(t => t.Id);

    private static string? ComoCuit(string texto)
    {
        var numeros = texto.Replace("-", "").Replace(".", "").Replace(" ", "");
        return numeros.Length == LargoCuit && numeros.All(char.IsAsciiDigit) ? numeros : null;
    }
}
