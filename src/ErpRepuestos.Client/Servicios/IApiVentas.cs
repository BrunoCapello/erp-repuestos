using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Contratos.Clientes;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Contratos.Ventas;

namespace ErpRepuestos.Client.Servicios;

/// <summary>Facturación, presupuestos y cambio de modo.</summary>
public interface IApiVentas
{
    /// <summary>Clientes activos por código, CUIT o palabras del nombre.</summary>
    Task<ResultadoApi<PaginaDto<ClienteResumenDto>>> BuscarClientesVentaAsync(string texto);

    Task<ResultadoApi<ClienteDto>> ObtenerClienteVentaAsync(Guid id);

    /// <param name="lista">Otra lista para este comprobante; null: la del cliente.</param>
    Task<ResultadoApi<BusquedaArticulosDto<ArticuloVentaDto>>> BuscarArticulosVentaAsync(string texto, Guid clienteId, string? lista = null);

    /// <summary>null si no hay un artículo con ese código.</summary>
    Task<ResultadoApi<ArticuloVentaDto?>> ArticuloVentaPorCodigoAsync(string codigo, Guid clienteId, string? lista = null);

    /// <summary>Vendedores activos, por código.</summary>
    Task<ResultadoApi<IReadOnlyList<VendedorDto>>> VendedoresAsync();

    /// <summary>Lo que debe el cliente en cuenta corriente.</summary>
    Task<ResultadoApi<SaldoClienteDto>> SaldoCuentaCorrienteAsync(Guid clienteId);

    /// <summary>Para ver el artículo mientras se vende.</summary>
    Task<ResultadoApi<FotoArticuloDto>> FotoArticuloAsync(Guid id);

    Task<ResultadoApi<ComprobanteDto>> ConfirmarComprobanteAsync(NuevoComprobanteDto pedido);

    /// <summary>Planilla de notas de pedido.</summary>
    Task<ResultadoApi<PlanillaPedidosDto>> NotasPedidoAsync(FiltroNotasPedidoDto filtro);

    Task<ResultadoApi<ComprobanteDto>> ObtenerComprobanteAsync(Guid id);

    /// <summary>Anula una nota de pedido o un remito.</summary>
    Task<ResultadoApi<ComprobanteDto>> AnularComprobanteAsync(Guid id, string? motivo = null);

    /// <summary>Comprobantes emitidos (facturas, notas, pedidos y remitos).</summary>
    Task<ResultadoApi<PaginaDto<ComprobanteResumenDto>>> BuscarComprobantesAsync(FiltroComprobantesDto filtro);

    /// <summary>Consulta de ventas (Ctrl+F10).</summary>
    Task<ResultadoApi<ConsultaVentasDto>> ConsultarVentasAsync(FiltroConsultaVentasDto filtro);

    Task<ResultadoApi<LibroIvaDto>> LibroIvaVentasAsync(FiltroLibroIvaDto filtro);

    /// <summary>Confirma el pendiente y corrige los renglones de una nota de pedido.</summary>
    Task<ResultadoApi<ComprobanteDto>> EditarNotaPedidoAsync(Guid id, EditarNotaPedidoDto datos);

    /// <summary>Notas de pedido y remitos del cliente con algo sin facturar.</summary>
    Task<ResultadoApi<IReadOnlyList<PendienteFacturarDto>>> PendientesAsync(Guid clienteId);

    /// <summary>Opciones de una tabla auxiliar ("ClaseComprobante", "CuentaContable", "Transporte", "CampoDinamico").</summary>
    Task<ResultadoApi<IReadOnlyList<ItemTablaDto>>> ListarTablaAsync(string tipo, bool inactivos = false);

    /// <param name="id">null: opción nueva.</param>
    Task<ResultadoApi<ItemTablaDto>> GuardarItemTablaAsync(string tipo, Guid? id, GuardarItemTablaDto datos);

    Task<ResultadoApi<ItemTablaDto>> CambiarActivoItemTablaAsync(string tipo, Guid id, bool activo);

    /// <summary>Entra en un modo (Ctrl+2). Devuelve una conexión con ese modo; esta sigue en el que estaba.</summary>
    Task<ResultadoApi<ClienteApi>> EntrarEnModoAsync(string modo, string? clave);

    Task<ResultadoApi<EstadoClavesModoDto>> EstadoClavesModoAsync();

    Task<ResultadoApi<EstadoClavesModoDto>> GuardarClavesModoAsync(ClavesModoDto claves);
}

/// <summary>Los clientes activos, para la barra de búsqueda.</summary>
public sealed class BuscadorClientes(IApiVentas api) : IBuscadorCuentas
{
    public async Task<ResultadoApi<IReadOnlyList<CuentaElegida>>> BuscarAsync(string texto)
    {
        var r = await api.BuscarClientesVentaAsync(texto);
        return !r.Correcto ? ResultadoApi<IReadOnlyList<CuentaElegida>>.Falla(r.Error!)
            : ResultadoApi<IReadOnlyList<CuentaElegida>>.Ok(
                r.Valor!.Items.Select(c => new CuentaElegida(c.Id, c.Codigo, c.RazonSocial, c.Cuit, c.NombreFantasia, c.Localidad)).ToList());
    }
}
