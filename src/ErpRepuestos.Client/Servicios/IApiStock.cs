using ErpRepuestos.Contratos.Inventario;

namespace ErpRepuestos.Client.Servicios;

/// <summary>Depósitos, consulta de stock y ajustes manuales.</summary>
public interface IApiStock
{
    Task<ResultadoApi<IReadOnlyList<DepositoDto>>> ListarDepositosAsync();

    Task<ResultadoApi<ConsultaStockDto>> ConsultarStockAsync(FiltroStockDto filtro);

    Task<ResultadoApi<StockArticuloDetalleDto>> StockDeArticuloAsync(Guid articuloId);

    Task<ResultadoApi<IReadOnlyList<MovimientoStockDto>>> MovimientosStockAsync(Guid articuloId);

    Task<ResultadoApi<StockArticuloDetalleDto>> AjustarStockAsync(NuevoAjusteStockDto ajuste);
}
