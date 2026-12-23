using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Contratos.Tesoreria;
using ErpRepuestos.Domain.Tesoreria;

namespace ErpRepuestos.Client.Servicios;

/// <summary>
/// Los bancos y las sucursales que se ofrecen al cargar un cheque, para buscarlos por número o por nombre. Las sucursales
/// se piden recién cuando se elige el banco. Sin conexión queda vacío y se puede escribir igual.
/// </summary>
public sealed class CatalogoBancos
{
    private readonly Dictionary<Guid, Task<IReadOnlyList<SucursalBancoDto>>> sucursales = [];
    private IApiFondos? api;

    public IReadOnlyList<ItemTablaDto> Bancos { get; private set; } = [];

    /// <summary>Se trajo la lista o se agregó uno.</summary>
    public event Action? Cambio;

    public async Task CargarAsync(IApiFondos api)
    {
        this.api = api;
        Bancos = (await api.BancosAsync()).Valor ?? Bancos;
        Cambio?.Invoke();
    }

    /// <summary>"011 - Nación". Sin número, solo el nombre.</summary>
    public static string Texto(string? codigo, string? nombre) =>
        string.IsNullOrEmpty(codigo) ? nombre ?? "" : string.IsNullOrEmpty(nombre) ? codigo : $"{codigo} - {nombre}";

    public ItemTablaDto? Banco(string? texto) => Igual(Bancos, texto, b => b.Codigo, b => b.Nombre);

    public ItemTablaDto? MejorBanco(string? texto) => Mejor(Bancos, texto, b => b.Codigo, b => b.Nombre);

    /// <summary>La que corresponde a lo escrito: por número, por nombre o por los dos. null: no hay ninguna así.</summary>
    public static T? Igual<T>(IEnumerable<T> opciones, string? texto, Func<T, string?> codigo, Func<T, string> nombre)
        where T : class
    {
        var t = texto?.Trim() ?? "";
        var numero = NumeroCheque.Codigo(t);
        return t.Length == 0 ? null : opciones.FirstOrDefault(o => (numero is not null && codigo(o) == numero)
            || nombre(o).Equals(t, StringComparison.CurrentCultureIgnoreCase) || Texto(codigo(o), nombre(o)).Equals(t, StringComparison.CurrentCultureIgnoreCase));
    }

    /// <summary>Con la que se completa lo que se empezó a escribir. Los números solo se completan enteros: "1" no es "150".</summary>
    public static T? Mejor<T>(IReadOnlyList<T> opciones, string? texto, Func<T, string?> codigo, Func<T, string> nombre)
        where T : class =>
        Igual(opciones, texto, codigo, nombre) ?? (NumeroCheque.Codigo(texto) is null ? Sugerencias.Mejor(opciones, texto, nombre) : null);

    public Task<IReadOnlyList<SucursalBancoDto>> SucursalesAsync(Guid bancoId)
    {
        if (!sucursales.TryGetValue(bancoId, out var pedido) || pedido is { IsCompletedSuccessfully: true, Result.Count: 0 })
        {
            sucursales[bancoId] = pedido = PedirAsync();
        }

        return pedido;

        async Task<IReadOnlyList<SucursalBancoDto>> PedirAsync() => api is null ? [] : (await api.SucursalesBancoAsync(bancoId)).Valor ?? [];
    }

    public async Task<ResultadoApi<BancoAgregadoDto>> AgregarAsync(AgregarBancoDto datos)
    {
        var r = await api!.AgregarBancoAsync(datos);
        if (r.Valor is { } agregado)
        {
            sucursales.Remove(agregado.Banco.Id);
            await CargarAsync(api);
        }

        return r;
    }
}
