using ErpRepuestos.Contratos.Compras;
using ErpRepuestos.Contratos.Tesoreria;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Contratos.Inventario;
using ErpRepuestos.Contratos.Ventas;

namespace ErpRepuestos.Client.Servicios;

/// <summary>Proveedores y comprobantes de compra.</summary>
public interface IApiCompras
{
    Task<ResultadoApi<PaginaDto<ProveedorResumenDto>>> ProveedoresAsync(FiltroProveedoresDto filtro);

    Task<ResultadoApi<ProveedorDto>> ProveedorAsync(Guid id);

    /// <summary>null si no hay ninguno con ese código.</summary>
    Task<ResultadoApi<ProveedorDto?>> ProveedorPorCodigoAsync(string codigo);

    /// <param name="id">null: uno nuevo.</param>
    Task<ResultadoApi<ProveedorDto>> GuardarProveedorAsync(Guid? id, GuardarProveedorDto datos);

    Task<ResultadoApi<ProveedorDto>> CambiarActivoProveedorAsync(Guid id, bool activo);

    /// <summary>Tablas auxiliares: "ClaseComprobante", "Transporte"...</summary>
    Task<ResultadoApi<IReadOnlyList<ItemTablaDto>>> ListarTablaAsync(string tipo, bool inactivos = false);

    Task<ResultadoApi<IReadOnlyList<DepositoDto>>> ListarDepositosAsync();

    Task<ResultadoApi<LibroIvaDto>> LibroIvaComprasAsync(FiltroLibroIvaDto filtro);

    /// <summary>Lo que se le debe, según el modo.</summary>
    Task<ResultadoApi<SaldoProveedorDto>> SaldoProveedorAsync(Guid id);

    Task<ResultadoApi<IReadOnlyList<ArticuloCompraDto>>> BuscarArticulosCompraAsync(string texto, Guid proveedorId);

    /// <summary>null si no hay ningún artículo activo con ese código.</summary>
    Task<ResultadoApi<ArticuloCompraDto?>> ArticuloCompraPorCodigoAsync(string codigo, Guid proveedorId);

    /// <summary>Los artículos a los que ese proveedor les da ese código.</summary>
    Task<ResultadoApi<IReadOnlyList<ArticuloCompraDto>>> ArticulosPorCodigoOrigenAsync(string codigo, Guid proveedorId);

    /// <summary>Lo que conviene pedir, por los pedidos de clientes y el stock mínimo.</summary>
    Task<ResultadoApi<IReadOnlyList<ArticuloCompraDto>>> FaltantesAsync(Guid proveedorId, bool soloDelProveedor);

    /// <summary>Lo que trae un proveedor, para generar la orden.</summary>
    Task<ResultadoApi<IReadOnlyList<ArticuloCompraDto>>> ArticulosDelProveedorAsync(FiltroArticulosProveedorDto filtro);

    /// <summary>Qué cobra cada proveedor por un artículo y lo vendido en los últimos meses.</summary>
    Task<ResultadoApi<PreciosArticuloDto>> PreciosArticuloAsync(Guid articuloId, int meses);

    /// <summary>El número que va a llevar la próxima orden de compra.</summary>
    Task<ResultadoApi<string>> ProximaOrdenAsync();

    Task<ResultadoApi<IReadOnlyList<CompraResumenDto>>> ComprasAsync(FiltroComprasDto filtro);

    Task<ResultadoApi<CompraDto>> CompraAsync(Guid id);

    Task<ResultadoApi<CompraDto>> GrabarCompraAsync(NuevaCompraDto datos);

    Task<ResultadoApi<CompraDto>> AnularCompraAsync(Guid id, string motivo);

    // Con qué se le puede pagar a un proveedor.

    Task<ResultadoApi<IReadOnlyList<ChequeDto>>> CarteraParaPagarAsync();

    Task<ResultadoApi<IReadOnlyList<ChequeraDto>>> ChequerasParaPagarAsync();
}

/// <summary>Los proveedores activos, para el buscador de cuentas.</summary>
public sealed class BuscadorProveedores(IApiCompras api) : IBuscadorCuentas
{
    public async Task<ResultadoApi<CuentaElegida?>> PorCodigoAsync(string codigo)
    {
        var r = await api.ProveedorPorCodigoAsync(codigo);
        return !r.Correcto ? ResultadoApi<CuentaElegida?>.Falla(r.Error!)
            : ResultadoApi<CuentaElegida?>.Ok(r.Valor is { } p ? new CuentaElegida(p.Id, p.Codigo, p.RazonSocial, p.Datos.Cuit) : null);
    }

    public async Task<ResultadoApi<IReadOnlyList<CuentaElegida>>> PorTextoAsync(string texto)
    {
        var r = await api.ProveedoresAsync(new FiltroProveedoresDto(texto, Tamano: 50));
        return !r.Correcto ? ResultadoApi<IReadOnlyList<CuentaElegida>>.Falla(r.Error!)
            : ResultadoApi<IReadOnlyList<CuentaElegida>>.Ok(r.Valor!.Items.Select(p => new CuentaElegida(p.Id, p.Codigo, p.RazonSocial, p.Cuit)).ToList());
    }
}

public sealed partial class ClienteApi : IApiCompras
{
    public Task<ResultadoApi<PaginaDto<ProveedorResumenDto>>> ProveedoresAsync(FiltroProveedoresDto f) => LeerAsync<PaginaDto<ProveedorResumenDto>>(
        "/proveedores" + Consulta(("texto", f.Texto), ("inactivos", f.Inactivos), ("pagina", f.Pagina), ("tamano", f.Tamano)));

    public Task<ResultadoApi<ProveedorDto>> ProveedorAsync(Guid id) => LeerAsync<ProveedorDto>($"/proveedores/{id}");

    public Task<ResultadoApi<ProveedorDto?>> ProveedorPorCodigoAsync(string codigo) =>
        ObtenerOpcionalAsync<ProveedorDto>($"/proveedores/codigo/{Uri.EscapeDataString(codigo.Trim())}");

    public Task<ResultadoApi<ProveedorDto>> GuardarProveedorAsync(Guid? id, GuardarProveedorDto datos) => GuardarAsync<ProveedorDto>("/proveedores", id, datos);

    public Task<ResultadoApi<ProveedorDto>> CambiarActivoProveedorAsync(Guid id, bool activo) =>
        MandarAsync<ProveedorDto>($"/proveedores/{id}/{(activo ? "reactivar" : "baja")}", null);

    public Task<ResultadoApi<SaldoProveedorDto>> SaldoProveedorAsync(Guid id) => LeerAsync<SaldoProveedorDto>($"/compras/proveedores/{id}/saldo");

    public Task<ResultadoApi<IReadOnlyList<ArticuloCompraDto>>> BuscarArticulosCompraAsync(string texto, Guid proveedorId) =>
        LeerAsync<IReadOnlyList<ArticuloCompraDto>>("/compras/articulos" + Consulta(("texto", texto), ("proveedorId", proveedorId)));

    public Task<ResultadoApi<ArticuloCompraDto?>> ArticuloCompraPorCodigoAsync(string codigo, Guid proveedorId) =>
        ObtenerOpcionalAsync<ArticuloCompraDto>($"/compras/articulos/codigo/{Uri.EscapeDataString(codigo)}" + Consulta(("proveedorId", proveedorId)));

    public Task<ResultadoApi<IReadOnlyList<ArticuloCompraDto>>> ArticulosPorCodigoOrigenAsync(string codigo, Guid proveedorId) =>
        LeerAsync<IReadOnlyList<ArticuloCompraDto>>("/compras/articulos/origen" + Consulta(("codigo", codigo), ("proveedorId", proveedorId)));

    public Task<ResultadoApi<IReadOnlyList<ArticuloCompraDto>>> FaltantesAsync(Guid proveedorId, bool soloDelProveedor) =>
        LeerAsync<IReadOnlyList<ArticuloCompraDto>>("/compras/faltantes" + Consulta(("proveedorId", proveedorId), ("soloDelProveedor", soloDelProveedor)));

    public Task<ResultadoApi<IReadOnlyList<ArticuloCompraDto>>> ArticulosDelProveedorAsync(FiltroArticulosProveedorDto f) => LeerAsync<IReadOnlyList<ArticuloCompraDto>>(
        "/compras/articulos/proveedor" + Consulta(("proveedorId", f.ProveedorId), ("codigoDesde", f.CodigoDesde), ("codigoHasta", f.CodigoHasta), ("descripcion", f.Descripcion),
            ("marca", f.Marca), ("rubro", f.Rubro), ("stock", f.Stock)));

    public Task<ResultadoApi<PreciosArticuloDto>> PreciosArticuloAsync(Guid articuloId, int meses) =>
        LeerAsync<PreciosArticuloDto>($"/compras/articulos/{articuloId}/precios" + Consulta(("meses", meses)));

    public Task<ResultadoApi<string>> ProximaOrdenAsync() => LeerAsync<string>("/compras/proxima-orden");

    public Task<ResultadoApi<IReadOnlyList<CompraResumenDto>>> ComprasAsync(FiltroComprasDto f) => LeerAsync<IReadOnlyList<CompraResumenDto>>("/compras/comprobantes" + Consulta(
        ("tipo", f.Tipo), ("desde", f.Desde), ("hasta", f.Hasta), ("texto", f.Texto), ("proveedorId", f.ProveedorId), ("pendientes", f.Pendientes), ("anulados", f.Anulados),
        ("porEntrega", f.PorEntrega), ("codigoArticulo", f.CodigoArticulo), ("articulo", f.Articulo), ("marca", f.Marca), ("rubro", f.Rubro),
        ("numeroDesde", f.NumeroDesde), ("numeroHasta", f.NumeroHasta), ("depositoId", f.DepositoId), ("usuario", f.Usuario)));

    public Task<ResultadoApi<CompraDto>> CompraAsync(Guid id) => LeerAsync<CompraDto>($"/compras/comprobantes/{id}");

    public Task<ResultadoApi<CompraDto>> GrabarCompraAsync(NuevaCompraDto datos) => MandarAsync<CompraDto>("/compras/comprobantes", datos);

    public Task<ResultadoApi<CompraDto>> AnularCompraAsync(Guid id, string motivo) => MandarAsync<CompraDto>($"/compras/comprobantes/{id}/anular", new AnularDto(motivo));
}
