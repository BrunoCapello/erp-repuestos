namespace ErpRepuestos.Contratos.Configuracion;

/// <param name="PideCae">Las facturas y notas piden el CAE al confirmarlas.</param>
/// <param name="Cuit">El de Datos de la empresa: es el que factura.</param>
/// <param name="PuntoVenta">El de las facturas.</param>
/// <param name="Pendientes">Comprobantes que esperan el CAE.</param>
public sealed record EstadoArcaDto(
    bool PideCae, string? Cuit, int PuntoVenta, CertificadoArcaDto? Produccion, CertificadoArcaDto? Homologacion,
    IReadOnlyList<PendienteCaeDto> Pendientes);

/// <param name="Vence">null si se armó el pedido y falta el certificado que da ARCA.</param>
public sealed record CertificadoArcaDto(DateOnly? Vence, string? Titular);

public sealed record PendienteCaeDto(Guid Id, string Numero, DateOnly Fecha, string RazonSocial, decimal Total, string? Motivo);

/// <param name="Certificado">.crt, .pem, .pfx o .p12.</param>
/// <param name="Clave">.key. No hace falta si viene adentro del .pfx o si el pedido se armó con el sistema.</param>
/// <param name="Contrasena">La del .pfx o de la clave, si tiene.</param>
public sealed record CargarCertificadoDto(byte[] Certificado, byte[]? Clave = null, string? Contrasena = null);

/// <param name="Texto">El pedido de certificado, para subir a ARCA.</param>
public sealed record PedidoCertificadoDto(string NombreArchivo, string Texto);

/// <param name="Numeraciones">El último de ARCA contra el próximo de acá.</param>
public sealed record PruebaArcaDto(string Mensaje, IReadOnlyList<NumeracionArcaDto> Numeraciones);

/// <param name="Coincide">El próximo de acá es el que sigue al último de ARCA.</param>
public sealed record NumeracionArcaDto(string Tipo, string Letra, string Nombre, long UltimoArca, long Proximo, bool Coincide);
