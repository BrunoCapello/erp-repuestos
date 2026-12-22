namespace ErpRepuestos.Contratos.Configuracion;

/// <param name="Tipo">"ClaseComprobante", "CuentaContable", "Transporte", "Banco", "Zona" o "CampoDinamico".</param>
/// <param name="PorDefecto">La que viene elegida en un comprobante nuevo.</param>
public sealed record ItemTablaDto(Guid Id, string Tipo, string? Codigo, string Nombre, bool PorDefecto, bool Activo);

public sealed record GuardarItemTablaDto(string? Codigo, string Nombre, bool PorDefecto = false);
