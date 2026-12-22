namespace ErpRepuestos.Contratos.Ventas;

/// <summary>Libro IVA de ventas o de compras. Vacío = todos.</summary>
/// <param name="Codigo">Código exacto del cliente o proveedor.</param>
/// <param name="Texto">Parte de la razón social.</param>
/// <param name="Tipo">"Factura", "NotaCredito" o "NotaDebito".</param>
/// <param name="Condicion">"Contado" o "CuentaCorriente".</param>
/// <param name="Vendedor">Solo en ventas.</param>
public sealed record FiltroLibroIvaDto(
    DateOnly? Desde = null,
    DateOnly? Hasta = null,
    string? Codigo = null,
    string? Texto = null,
    string? Tipo = null,
    string? Letra = null,
    string? Condicion = null,
    string? Provincia = null,
    string? Localidad = null,
    string? Zona = null,
    string? Vendedor = null,
    Guid? DepositoId = null);

/// <summary>Un comprobante del libro, en pesos. Las notas de crédito van en negativo.</summary>
/// <param name="Fecha">En compras, la fecha imputable.</param>
/// <param name="Tipo">"FA", "NCB"...</param>
public sealed record RenglonLibroIvaDto(
    Guid Id,
    DateOnly Fecha,
    string Tipo,
    string Numero,
    string Codigo,
    string RazonSocial,
    string? Cuit,
    string CondicionIva,
    string? Provincia,
    ImportesIvaDto Importes);

/// <summary>Cada columna del libro. Neto + Exento + Iva + internos + percepciones + otros = Total.</summary>
public sealed record ImportesIvaDto(
    decimal Neto,
    decimal Exento,
    decimal Iva21,
    decimal Iva105,
    decimal Iva27,
    decimal ImpuestosInternos,
    decimal PercepcionIva,
    decimal PercepcionIibb,
    decimal Otros,
    decimal Total)
{
    public decimal Percepciones => PercepcionIva + PercepcionIibb;

    public decimal Iva => Iva21 + Iva105 + Iva27;

    public static ImportesIvaDto Cero { get; } = new(0, 0, 0, 0, 0, 0, 0, 0, 0, 0);

    public static ImportesIvaDto operator +(ImportesIvaDto a, ImportesIvaDto b) => new(
        a.Neto + b.Neto, a.Exento + b.Exento, a.Iva21 + b.Iva21, a.Iva105 + b.Iva105, a.Iva27 + b.Iva27, a.ImpuestosInternos + b.ImpuestosInternos,
        a.PercepcionIva + b.PercepcionIva, a.PercepcionIibb + b.PercepcionIibb, a.Otros + b.Otros, a.Total + b.Total);
}

/// <summary>Un renglón del resumen: por alícuota o por tipo de comprobante.</summary>
/// <param name="Cantidad">Comprobantes; null en el resumen por alícuota.</param>
public sealed record ResumenIvaDto(string Nombre, int? Cantidad, decimal Neto, decimal Iva, decimal Total);

public sealed record LibroIvaDto(
    IReadOnlyList<RenglonLibroIvaDto> Renglones,
    ImportesIvaDto Totales,
    IReadOnlyList<ResumenIvaDto> PorAlicuota,
    IReadOnlyList<ResumenIvaDto> PorComprobante);
