using ErpRepuestos.Contratos.Compras;
using ErpRepuestos.Contratos.Tesoreria;
using ErpRepuestos.Contratos.Ventas;

namespace ErpRepuestos.Contratos.Configuracion;

/// <summary>Datos propios que salen impresos.</summary>
/// <param name="CondicionIva">"ResponsableInscripto", "Monotributo" o "Exento".</param>
/// <param name="PrefijoCodigo">Se antepone al código del artículo en facturas, remitos y etiquetas.</param>
/// <param name="Logo">PNG o JPG de hasta 512 KB. null: sin logo.</param>
public sealed record EmpresaDto(
    string Nombre,
    string? RazonSocial = null,
    string? Cuit = null,
    string CondicionIva = "ResponsableInscripto",
    string? IngresosBrutos = null,
    DateOnly? InicioActividades = null,
    string? Direccion = null,
    string? Localidad = null,
    string? Provincia = null,
    string? CodigoPostal = null,
    string? Telefono = null,
    string? Email = null,
    string? PrefijoCodigo = null,
    string? Pie = null,
    byte[]? Logo = null);

/// <summary>El cliente o proveedor, para el encabezado del impreso.</summary>
public sealed record DatosTitularDto(
    string Codigo,
    string RazonSocial,
    string? Cuit,
    string CondicionIva,
    string? Direccion,
    string? Localidad,
    string? Provincia,
    string? CodigoPostal,
    string? Telefono,
    string? Documento = null);

/// <summary>Todo lo que hace falta para imprimir un comprobante. Viene cargado solo uno: venta, compra o recibo.</summary>
/// <param name="Ubicaciones">Dónde está guardado cada artículo, por Id.</param>
/// <param name="EsPago">El recibo es un pago a un proveedor (orden de pago).</param>
public sealed record ParaImprimirDto(
    EmpresaDto Empresa,
    DatosTitularDto Titular,
    string? Deposito,
    IReadOnlyDictionary<Guid, string> Ubicaciones,
    ComprobanteDto? Venta = null,
    CompraDto? Compra = null,
    ReciboDto? Recibo = null,
    bool EsPago = false);
