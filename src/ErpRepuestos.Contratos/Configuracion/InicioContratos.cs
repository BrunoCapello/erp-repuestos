namespace ErpRepuestos.Contratos.Configuracion;

/// <summary>Algo para mirar en la pantalla de inicio. Los que están en cero no se mandan.</summary>
/// <param name="Clave">
/// "Cotizacion", "PedidosPendientes", "RemitosSinFacturar", "DeudaVencida", "DeudaPorVencer", "PagosVencidos", "OrdenesPendientes", "Faltantes",
/// "ChequesParaDepositar" o "ChequesPorDebitarse".
/// </param>
/// <param name="Importe">En pesos.</param>
/// <param name="Fecha">De la cotización: desde cuándo rige.</param>
public sealed record AvisoInicioDto(string Clave, int Cantidad, decimal? Importe = null, DateTimeOffset? Fecha = null);
