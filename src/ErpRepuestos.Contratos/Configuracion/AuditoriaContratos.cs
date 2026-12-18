namespace ErpRepuestos.Contratos.Configuracion;

/// <summary>Un campo cambiado, ya en texto para mostrar.</summary>
public sealed record CambioDto(string Campo, string? Antes, string? Despues);

/// <param name="Registro">Nombre legible del registro afectado (usuario, rol, depósito...), si se puede resolver.</param>
public sealed record RegistroAuditoriaDto(
    long Id,
    DateTimeOffset Fecha,
    string Usuario,
    string Accion,
    string AccionTexto,
    string Entidad,
    string EntidadTexto,
    string EntidadId,
    string? Registro,
    IReadOnlyList<CambioDto> Cambios);

public sealed record PaginaDto<T>(IReadOnlyList<T> Items, int Total, int Pagina, int TamanoPagina);

/// <summary>Valores posibles para los filtros de la pantalla.</summary>
public sealed record FiltrosAuditoriaDto(
    IReadOnlyList<string> Usuarios,
    IReadOnlyList<OpcionDto> Acciones,
    IReadOnlyList<OpcionDto> Entidades);

public sealed record OpcionDto(string Valor, string Texto);
