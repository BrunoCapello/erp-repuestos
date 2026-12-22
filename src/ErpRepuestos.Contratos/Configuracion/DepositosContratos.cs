namespace ErpRepuestos.Contratos.Configuracion;

/// <param name="Principal">El que se propone en ventas y compras.</param>
/// <param name="Unidades">Stock total que tiene hoy.</param>
public sealed record DepositoFichaDto(Guid Id, string Nombre, string? Direccion, bool Principal, bool Activo, decimal Unidades);

public sealed record GuardarDepositoDto(string Nombre, string? Direccion = null, bool Principal = false);

/// <param name="Circuito">"Blanco" (facturas) o "Negro" (presupuestos).</param>
public sealed record PuntoVentaDto(string Circuito, int Numero, IReadOnlyList<NumeracionDto> Numeraciones);

/// <param name="Tipo">"Factura", "NotaCredito", "NotaDebito", "NotaPedido", "Remito", "Recibo" u "OrdenPago".</param>
/// <param name="Letra">"A", "B" o "X" si el comprobante no lleva letra.</param>
/// <param name="Ultimo">El más alto ya emitido en ese punto de venta; cero si no hay.</param>
public sealed record NumeracionDto(string Tipo, string Letra, string Nombre, long Ultimo, long Proximo);

public sealed record GuardarPuntoVentaDto(int Numero, IReadOnlyList<ProximoNumeroDto> Proximos);

public sealed record ProximoNumeroDto(string Tipo, string Letra, long Proximo);
