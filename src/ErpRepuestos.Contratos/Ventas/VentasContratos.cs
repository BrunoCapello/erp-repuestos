namespace ErpRepuestos.Contratos.Ventas;

/// <summary>Cambio de modo (Ctrl+2). Modo: "Blanco", "Negro" o "Gris". Volver a blanco no pide clave.</summary>
public sealed record CambioModoDto(string Modo, string? Clave);

/// <summary>Claves de los modos (las carga el administrador). Vacío: no se cambia la que estaba.</summary>
public sealed record ClavesModoDto(string? ClaveNegro, string? ClaveGris);

/// <summary>Qué modos tienen clave cargada (las claves nunca se devuelven).</summary>
public sealed record EstadoClavesModoDto(bool NegroConfigurado, bool GrisConfigurado);

/// <summary>
/// Un artículo para elegir en la venta, con el precio de la lista del cliente (ya con su descuento o recargo).
/// </summary>
/// <param name="PrecioConIva">Precio final de la lista del cliente.</param>
/// <param name="PrecioNeto">El mismo precio sin IVA.</param>
/// <param name="DescuentoMaximo">Tope de descuento del artículo para la lista del cliente. Vacío: sin tope.</param>
/// <param name="PorRecibir">Ingreso pendiente: pedido en órdenes de compra y todavía sin llegar.</param>
/// <param name="Proveedor">El del último ingreso. Solo se ve en pantalla: no sale impreso.</param>
public sealed record ArticuloVentaDto(
    Guid Id,
    string Codigo,
    string Descripcion,
    string? Marca,
    string? Ubicacion,
    decimal Stock,
    decimal PrecioNeto,
    decimal PrecioConIva,
    string AlicuotaIva,
    decimal? DescuentoMaximo,
    bool PermiteStockNegativo,
    decimal Comprometido = 0,
    string? Rubro = null,
    string? Familia = null,
    decimal ImpuestoInterno = 0,
    int? GarantiaMeses = null,
    DateTimeOffset? CostoModificadoEn = null,
    decimal PorRecibir = 0,
    string? Proveedor = null,
    bool TieneFoto = false,
    decimal Bonificacion = 0,
    string? CodigoProveedor = null)
{
    /// <summary>Lo que queda para vender: el stock menos lo comprometido en notas de pedido.</summary>
    public decimal Remanente => Stock - Comprometido;
}

/// <summary>
/// Un renglón del comprobante. Precio: el que se ve en pantalla (sin IVA en factura A; con IVA en factura B y
/// presupuesto). Vacío: el de la lista del cliente. En las notas de crédito la cantidad va en negativo.
/// </summary>
public sealed record NuevoItemDto(
    Guid? ArticuloId,
    decimal Cantidad,
    decimal? PrecioUnitario = null,
    decimal Bonificacion = 0,
    string? Descripcion = null,
    long? ItemOrigenId = null);

/// <summary>
/// Medio: "Efectivo", "Dolares", "Tarjeta", "Transferencia", "Cheque", "Retencion", "SaldoAFavor" o "CuentaCorriente".
/// Importe en pesos (negativo en las notas de crédito). Dólares: MontoDolares y Cotizacion; el importe es su producto.
/// Tarjeta: Detalle (tarjeta y plan), Cuotas y Numero (cupón). Transferencia: Detalle (cuenta).
/// Cheque: Detalle (banco), Numero y Fecha. Retención: Detalle (impuesto) y Numero (certificado).
/// En un pago a proveedor, "Cheque" es uno de la cartera (ChequeId; el importe es el suyo) y "ChequePropio" se emite:
/// CuentaId, Numero, Fecha y si es electrónico.
/// </summary>
public sealed record NuevoPagoDto(
    string Medio,
    decimal Importe,
    string? Detalle = null,
    string? Numero = null,
    int? Cuotas = null,
    decimal? MontoDolares = null,
    decimal? Cotizacion = null,
    DateOnly? Fecha = null,
    DatosChequeDto? Cheque = null,
    Guid? ChequeId = null,
    Guid? CuentaId = null);

/// <summary>Los demás datos de un cheque recibido. Se pueden completar después, en la cartera.</summary>
/// <param name="DelCliente">El cheque es del mismo cliente que lo entrega.</param>
/// <param name="FechaClearing">Cuándo se acredita. Vacío: 2 días después de la fecha del cheque.</param>
/// <param name="CodigoBanco">El número del banco (3 cifras). Vacío: se busca por el nombre.</param>
public sealed record DatosChequeDto(
    string? Sucursal = null,
    DateOnly? FechaClearing = null,
    bool DelCliente = false,
    bool Electronico = false,
    string? CodigoElectronico = null,
    bool NoALaOrden = false,
    bool Cruzado = false,
    string? Cuit = null,
    string? NumeroCuenta = null,
    string? Titular = null,
    string? CodigoBanco = null,
    string? CodigoSucursal = null);

/// <summary>La cuenta corriente de un cliente en pocos números, para la factura.</summary>
/// <param name="Saldo">Lo que debe.</param>
/// <param name="Cheques">Cheques suyos que todavía no se cobraron: ocupan límite de crédito.</param>
/// <param name="SinFacturar">Notas de pedido y remitos sin facturar: también ocupan límite.</param>
/// <param name="AFavor">Notas de crédito y pagos a cuenta sin usar: sirven para pagar una factura de contado.</param>
public sealed record SaldoClienteDto(decimal Saldo, decimal Cheques, decimal SinFacturar = 0, decimal AFavor = 0);

/// <summary>Un importe que va a otra cuenta contable, como se ve en pantalla. Se suma al total, gravado al 21 %.</summary>
public sealed record OtraCuentaDto(string Cuenta, decimal Importe);

/// <summary>Un dato propio del comercio en el comprobante (ej. "Patente": "AB123CD").</summary>
public sealed record CampoDinamicoDto(string Nombre, string Valor);

/// <summary>Tipo: "Factura", "NotaCredito", "NotaDebito", "NotaPedido" o "Remito". En modo negro, la factura es un presupuesto.</summary>
/// <param name="CondicionVenta">"Contado" (se cobra con Pagos) o "CuentaCorriente" (el total va a la cuenta; Pagos vacío).</param>
/// <param name="Lista">Lista de precios para este comprobante; vacío: la del cliente.</param>
/// <param name="Flete">Como se ve en pantalla (con IVA si los precios van con IVA).</param>
/// <param name="Moneda">"Pesos" o "Dolares": cómo se muestra. Los importes van siempre en pesos; en dólares, Cotizacion es obligatoria.</param>
/// <param name="FechaEntrega">Nota de pedido: para cuándo se prometió.</param>
/// <param name="Prioridad">Nota de pedido: de 1 (urgente) a 9.</param>
/// <param name="ValidaCuentaCorriente">Si es falso, no se controla el límite de crédito del cliente en este comprobante.</param>
/// <param name="DescuentoImporte">Descuento general en pesos, positivo y como se ve en pantalla. Va en lugar de DescuentoPorcentaje, no se suman.</param>
/// <param name="GeneraRemito">Factura: hace también el remito, ya facturado, para acompañar la mercadería.</param>
public sealed record NuevoComprobanteDto(
    string Tipo,
    Guid ClienteId,
    IReadOnlyList<NuevoItemDto> Items,
    IReadOnlyList<NuevoPagoDto> Pagos,
    decimal DescuentoPorcentaje = 0,
    Guid? DepositoId = null,
    string? Vendedor = null,
    Guid? ComprobanteAsociadoId = null,
    string? Observaciones = null,
    DateOnly? Fecha = null,
    string CondicionVenta = "Contado",
    string? Lista = null,
    decimal Flete = 0,
    DateOnly? FechaVencimiento = null,
    bool GeneraRemito = false,
    int? Bultos = null,
    string Moneda = "Pesos",
    decimal? Cotizacion = null,
    string? ClaseComprobante = null,
    string? CuentaContable = null,
    string? Transporte = null,
    IReadOnlyList<OtraCuentaDto>? OtrasCuentas = null,
    IReadOnlyList<CampoDinamicoDto>? CamposDinamicos = null,
    DateOnly? FechaEntrega = null,
    int? Prioridad = null,
    decimal DescuentoImporte = 0,
    bool ValidaCuentaCorriente = true);

public sealed record ItemComprobanteDto(
    int Linea,
    Guid? ArticuloId,
    string? Codigo,
    string Descripcion,
    decimal Cantidad,
    decimal PrecioUnitario,
    decimal Bonificacion,
    decimal Total,
    string AlicuotaIva,
    long Id = 0,
    decimal CantidadFacturada = 0,
    decimal CantidadConfirmada = 0,
    decimal ImpuestoInterno = 0,
    int? GarantiaMeses = null);

public sealed record PagoComprobanteDto(
    string Medio,
    decimal Importe,
    string? Detalle,
    string? Numero,
    int? Cuotas,
    decimal? MontoDolares,
    decimal? Cotizacion,
    DateOnly? Fecha);

/// <param name="Nombre">"Factura", "Presupuesto", "Nota de crédito"...</param>
/// <param name="NumeroCompleto">Ej. "FB 0005-00000123".</param>
/// <param name="PreciosConIva">Si los precios de los ítems incluyen IVA (factura B y presupuesto).</param>
public sealed record ComprobanteDto(
    Guid Id,
    string Circuito,
    string Tipo,
    string Nombre,
    string Letra,
    int PuntoVenta,
    long Numero,
    string NumeroCompleto,
    DateOnly Fecha,
    DateTimeOffset RegistradoEn,
    string Usuario,
    string Vendedor,
    Guid ClienteId,
    string ClienteCodigo,
    string RazonSocial,
    string? Cuit,
    string CondicionIva,
    string Lista,
    bool PreciosConIva,
    decimal DescuentoPorcentaje,
    decimal Subtotal,
    decimal Neto,
    decimal Iva21,
    decimal Iva105,
    decimal Exento,
    decimal Total,
    decimal ImporteCuentaCorriente,
    Guid? ComprobanteAsociadoId,
    string? Observaciones,
    string? Cae,
    IReadOnlyList<ItemComprobanteDto> Items,
    IReadOnlyList<PagoComprobanteDto> Pagos,
    string CondicionVenta = "Contado",
    decimal Flete = 0,
    DateOnly? FechaVencimiento = null,
    int? Bultos = null,
    Guid? RemitoId = null,
    string Moneda = "Pesos",
    decimal? Cotizacion = null,
    string? ClaseComprobante = null,
    string? CuentaContable = null,
    string? Transporte = null,
    decimal ImpuestosInternos = 0,
    IReadOnlyList<OtraCuentaDto>? OtrasCuentas = null,
    IReadOnlyList<CampoDinamicoDto>? CamposDinamicos = null,
    DateOnly? FechaEntrega = null,
    int? Prioridad = null,
    bool Anulado = false,
    string? MotivoAnulacion = null,
    string? AnuladoPor = null,
    DateTimeOffset? AnuladoEn = null,
    decimal DescuentoImporte = 0,
    bool ValidaCuentaCorriente = true,
    DateOnly? CaeVencimiento = null,
    bool CaePendiente = false,
    string? MensajeArca = null);

/// <summary>Motivo de la anulación de una nota de pedido o un remito.</summary>
public sealed record AnularDto(string? Motivo);

public sealed record ComprobanteResumenDto(
    Guid Id,
    string Nombre,
    string NumeroCompleto,
    DateOnly Fecha,
    string ClienteCodigo,
    string RazonSocial,
    decimal Total,
    string Vendedor,
    string Tipo = "",
    string CondicionVenta = "",
    bool Anulado = false,
    bool SinFacturar = false,
    bool CaePendiente = false);

/// <param name="Tipo">"Factura", "NotaCredito", "NotaDebito", "NotaPedido" o "Remito". Vacío: todos.</param>
/// <param name="Texto">Razón social (parte), código exacto del cliente o número del comprobante.</param>
/// <param name="SinFacturar">Solo notas de pedido y remitos vigentes con algo sin facturar.</param>
public sealed record FiltroComprobantesDto(
    DateOnly? Desde = null,
    DateOnly? Hasta = null,
    Guid? ClienteId = null,
    string? Tipo = null,
    int Pagina = 1,
    int TamanoPagina = 50,
    string? Texto = null,
    bool SinFacturar = false);

/// <param name="Circuito">"Blanco" (facturas), "Negro" (presupuestos) o vacío (los dos). Solo cuenta en modo gris: en blanco y en negro se ve lo de cada uno.</param>
/// <param name="Texto">El cliente: código, CUIT completo o palabras del nombre.</param>
public sealed record FiltroConsultaVentasDto(
    DateOnly? Desde = null,
    DateOnly? Hasta = null,
    string? Circuito = null,
    string? Texto = null,
    string? Vendedor = null);

/// <summary>Una venta de la consulta. Las notas de crédito van en negativo.</summary>
public sealed record VentaDto(
    Guid Id,
    string Nombre,
    string NumeroCompleto,
    DateOnly Fecha,
    string ClienteCodigo,
    string RazonSocial,
    string? Cuit,
    string Vendedor,
    string CondicionVenta,
    decimal Neto,
    decimal Iva21,
    decimal Iva105,
    decimal Exento,
    decimal ImpuestosInternos,
    decimal Total);

/// <summary>Lo vendido agrupado por artículo, cliente, vendedor o medio de pago.</summary>
/// <param name="Cantidad">Unidades (por artículo) o comprobantes (en los demás).</param>
/// <param name="Neto">Sin IVA. En los medios de pago, vacío.</param>
/// <param name="Comision">Por vendedor: su porcentaje sobre el neto.</param>
public sealed record GrupoVentaDto(string? Codigo, string Nombre, decimal Cantidad, decimal? Neto, decimal Total, decimal? Comision = null);

/// <param name="Comprobantes">Los más nuevos primero, hasta un máximo; los totales y los resúmenes son de todos.</param>
public sealed record ConsultaVentasDto(
    IReadOnlyList<VentaDto> Comprobantes,
    int Cantidad,
    decimal Neto,
    decimal Iva21,
    decimal Iva105,
    decimal Exento,
    decimal ImpuestosInternos,
    decimal Total,
    IReadOnlyList<GrupoVentaDto> PorArticulo,
    IReadOnlyList<GrupoVentaDto> PorCliente,
    IReadOnlyList<GrupoVentaDto> PorVendedor,
    IReadOnlyList<GrupoVentaDto> PorMedio);

/// <summary>Una nota de pedido o un remito con renglones sin facturar, para traerlos a la factura.</summary>
public sealed record PendienteFacturarDto(
    Guid Id,
    string Nombre,
    string NumeroCompleto,
    DateOnly Fecha,
    decimal Total,
    IReadOnlyList<ItemPendienteDto> Items,
    decimal DescuentoPorcentaje = 0,
    bool ValidaCuentaCorriente = true,
    bool EsRemito = false,
    string? Transporte = null);

/// <param name="ItemId">Va en NuevoItemDto.ItemOrigenId al facturar.</param>
/// <param name="PrecioUnitario">El del pedido o remito, como se ve en la factura (con o sin IVA).</param>
/// <param name="CodigosOrigen">Los que le da cada proveedor que lo trae, para buscarlo.</param>
public sealed record ItemPendienteDto(
    long ItemId,
    decimal Pendiente,
    decimal PrecioUnitario,
    decimal Bonificacion,
    ArticuloVentaDto Articulo,
    int Linea = 0,
    IReadOnlyList<string>? CodigosOrigen = null);

/// <summary>Una fila de la planilla de notas de pedido.</summary>
/// <param name="Pedido">Suma de lo pedido.</param>
/// <param name="Confirmado">Suma de lo confirmado para entregar (Pendiente).</param>
/// <param name="Facturado">Suma de lo ya facturado.</param>
public sealed record NotaPedidoResumenDto(
    Guid Id,
    string NumeroCompleto,
    DateOnly Fecha,
    string ClienteCodigo,
    string RazonSocial,
    string Vendedor,
    decimal Total,
    decimal Pedido,
    decimal Confirmado,
    decimal Facturado,
    bool Anulado,
    DateOnly? FechaEntrega = null,
    int? Prioridad = null,
    string? Telefono = null);

/// <summary>Cuántas notas de pedido hay en un estado y cuánto suman (el sumario al pie de la planilla).</summary>
/// <param name="Estado">"SinEmpezar", "EnProceso", "Preparado", "Finalizado" o "Anulado".</param>
public sealed record TotalEstadoDto(string Estado, int Cantidad, decimal Total);

/// <summary>Una página de la planilla. El sumario es de todo lo filtrado, no solo de la página.</summary>
public sealed record PlanillaPedidosDto(
    IReadOnlyList<NotaPedidoResumenDto> Items, int Total, int Pagina, int TamanoPagina, IReadOnlyList<TotalEstadoDto> Sumario);

/// <param name="Texto">Razón social (parte), código exacto del cliente o número de la nota.</param>
/// <param name="PorEntrega">Desde y Hasta filtran por la fecha de entrega, no por la del comprobante.</param>
/// <param name="SinEmpezar">Las que no tienen nada confirmado.</param>
/// <param name="EnProceso">Con una parte confirmada.</param>
/// <param name="Preparados">Con todo confirmado y algo sin facturar.</param>
/// <param name="Finalizados">Facturadas del todo.</param>
public sealed record FiltroNotasPedidoDto(
    string? Texto = null,
    DateOnly? Desde = null,
    DateOnly? Hasta = null,
    bool PorEntrega = false,
    string? Vendedor = null,
    bool SinEmpezar = true,
    bool EnProceso = true,
    bool Finalizados = false,
    bool Anulados = false,
    int Pagina = 1,
    int TamanoPagina = 100,
    bool Preparados = true);

/// <summary>Un renglón de la nota de pedido en la planilla. ItemId vacío: renglón nuevo.</summary>
/// <param name="CantidadConfirmada">El "Pendiente": lo que hay para entregar y se va a facturar.</param>
/// <param name="PrecioUnitario">Como se ve (con o sin IVA); vacío: el que tenía, o el de lista si es nuevo o cambió el artículo.</param>
public sealed record RenglonNotaPedidoDto(
    long? ItemId,
    Guid? ArticuloId,
    decimal Cantidad,
    decimal CantidadConfirmada,
    decimal Bonificacion = 0,
    decimal? PrecioUnitario = null);

/// <summary>Todos los renglones como quedan; los que no vienen se borran.</summary>
/// <param name="Cabecera">Entrega, prioridad, transporte y comentarios como quedan. Vacío: no se tocan.</param>
public sealed record EditarNotaPedidoDto(IReadOnlyList<RenglonNotaPedidoDto> Items, CabeceraNotaPedidoDto? Cabecera = null);

/// <param name="ValidaCuentaCorriente">Vacío: queda como estaba.</param>
public sealed record CabeceraNotaPedidoDto(
    DateOnly? FechaEntrega, int? Prioridad, string? Transporte, string? Observaciones, bool? ValidaCuentaCorriente = null);
