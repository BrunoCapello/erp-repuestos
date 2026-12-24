using System.Net.Http.Json;
using ErpRepuestos.Contratos.Configuracion;

namespace ErpRepuestos.Client.Servicios;

/// <summary>Qué se imprime: define de dónde salen los datos.</summary>
public enum ClaseImpreso
{
    /// <summary>Factura, presupuesto, nota de crédito o débito, nota de pedido o remito.</summary>
    Venta,

    /// <summary>Orden de compra o comprobante de un proveedor.</summary>
    Compra,

    /// <summary>Cobro a un cliente.</summary>
    Recibo,

    /// <summary>Pago a un proveedor.</summary>
    Pago,
}

/// <summary>Datos de la empresa e impresión de comprobantes.</summary>
public interface IApiEmpresa
{
    Task<ResultadoApi<EmpresaDto>> EmpresaAsync();

    Task<ResultadoApi<EmpresaDto>> GuardarEmpresaAsync(EmpresaDto datos);

    Task<ResultadoApi<ParaImprimirDto>> ParaImprimirAsync(ClaseImpreso clase, Guid id);

    /// <summary>Todos, también los dados de baja.</summary>
    Task<ResultadoApi<IReadOnlyList<DepositoFichaDto>>> FichasDepositosAsync();

    /// <param name="id">null: uno nuevo.</param>
    Task<ResultadoApi<DepositoFichaDto>> GuardarDepositoAsync(Guid? id, GuardarDepositoDto datos);

    Task<ResultadoApi<DepositoFichaDto>> CambiarActivoDepositoAsync(Guid id, bool activo);

    /// <param name="numero">null: el punto de venta que está en uso.</param>
    Task<ResultadoApi<PuntoVentaDto>> PuntoVentaAsync(string circuito, int? numero = null);

    Task<ResultadoApi<PuntoVentaDto>> GuardarPuntoVentaAsync(string circuito, GuardarPuntoVentaDto datos);

    /// <summary>Lo que hay para mirar en la pantalla de inicio.</summary>
    Task<ResultadoApi<IReadOnlyList<AvisoInicioDto>>> AvisosInicioAsync();

    Task<ResultadoApi<EstadoBackupsDto>> BackupsAsync();

    Task<ResultadoApi<EstadoBackupsDto>> GuardarBackupsAsync(GuardarBackupsDto datos);

    /// <summary>Si tarda, vuelve antes de terminar con EnCurso.</summary>
    Task<ResultadoApi<EstadoBackupsDto>> HacerBackupAsync();

    Task<ResultadoApi<EstadoArcaDto>> ArcaAsync();

    /// <param name="ambiente">"Produccion" o "Homologacion" (el ARCA de pruebas).</param>
    Task<ResultadoApi<PedidoCertificadoDto>> PedirCertificadoArcaAsync(string ambiente);

    Task<ResultadoApi<EstadoArcaDto>> CargarCertificadoArcaAsync(string ambiente, CargarCertificadoDto datos);

    Task<ResultadoApi<PruebaArcaDto>> ProbarArcaAsync(string ambiente);

    /// <summary>En el ARCA de pruebas: no vale ni se graba.</summary>
    Task<ResultadoApi<PruebaArcaDto>> FacturaDePruebaArcaAsync();

    Task<ResultadoApi<PruebaArcaDto>> SeguirNumeracionArcaAsync();

    Task<ResultadoApi<EstadoArcaDto>> ActivarArcaAsync(bool activo);

    /// <summary>Vuelve a pedir el CAE de los que esperan.</summary>
    Task<ResultadoApi<EstadoArcaDto>> PedirCaePendientesAsync();

    Task<ResultadoApi<DatosEtiquetasDto>> EtiquetasAsync();

    Task<ResultadoApi<FormatoEtiquetasDto>> GuardarFormatoEtiquetasAsync(FormatoEtiquetasDto formato);
}

public sealed partial class ClienteApi : IApiEmpresa
{
    public Task<ResultadoApi<EmpresaDto>> EmpresaAsync() => LeerAsync<EmpresaDto>("/configuracion/empresa");

    public Task<ResultadoApi<EmpresaDto>> GuardarEmpresaAsync(EmpresaDto datos) =>
        EnviarAsync<EmpresaDto>(() => http.PutAsJsonAsync("/configuracion/empresa", datos));

    public Task<ResultadoApi<ParaImprimirDto>> ParaImprimirAsync(ClaseImpreso clase, Guid id) =>
        LeerAsync<ParaImprimirDto>($"/impresion/{clase.ToString().ToLowerInvariant()}/{id}");

    public Task<ResultadoApi<IReadOnlyList<DepositoFichaDto>>> FichasDepositosAsync() =>
        LeerAsync<IReadOnlyList<DepositoFichaDto>>("/configuracion/depositos");

    public Task<ResultadoApi<DepositoFichaDto>> GuardarDepositoAsync(Guid? id, GuardarDepositoDto datos) =>
        EnviarAsync<DepositoFichaDto>(() => id is null
            ? http.PostAsJsonAsync("/configuracion/depositos", datos)
            : http.PutAsJsonAsync($"/configuracion/depositos/{id}", datos));

    public Task<ResultadoApi<DepositoFichaDto>> CambiarActivoDepositoAsync(Guid id, bool activo) =>
        EnviarAsync<DepositoFichaDto>(() => http.PutAsync($"/configuracion/depositos/{id}/activo?valor={(activo ? "true" : "false")}", null));

    public Task<ResultadoApi<PuntoVentaDto>> PuntoVentaAsync(string circuito, int? numero = null) =>
        LeerAsync<PuntoVentaDto>($"/configuracion/puntos-venta/{circuito}{(numero is null ? "" : $"?numero={numero}")}");

    public Task<ResultadoApi<PuntoVentaDto>> GuardarPuntoVentaAsync(string circuito, GuardarPuntoVentaDto datos) =>
        EnviarAsync<PuntoVentaDto>(() => http.PutAsJsonAsync($"/configuracion/puntos-venta/{circuito}", datos));

    public Task<ResultadoApi<IReadOnlyList<AvisoInicioDto>>> AvisosInicioAsync() => LeerAsync<IReadOnlyList<AvisoInicioDto>>("/inicio");

    public Task<ResultadoApi<EstadoBackupsDto>> BackupsAsync() => LeerAsync<EstadoBackupsDto>("/configuracion/backups");

    public Task<ResultadoApi<EstadoBackupsDto>> GuardarBackupsAsync(GuardarBackupsDto datos) =>
        EnviarAsync<EstadoBackupsDto>(() => http.PutAsJsonAsync("/configuracion/backups", datos));

    public Task<ResultadoApi<EstadoBackupsDto>> HacerBackupAsync() => EnviarAsync<EstadoBackupsDto>(() => http.PostAsync("/configuracion/backups/hacer", null));

    public Task<ResultadoApi<EstadoArcaDto>> ArcaAsync() => LeerAsync<EstadoArcaDto>("/configuracion/arca");

    public Task<ResultadoApi<PedidoCertificadoDto>> PedirCertificadoArcaAsync(string ambiente) => ArcaAsync<PedidoCertificadoDto>($"/{ambiente}/pedido");

    public Task<ResultadoApi<EstadoArcaDto>> CargarCertificadoArcaAsync(string ambiente, CargarCertificadoDto datos) =>
        EnviarAsync<EstadoArcaDto>(() => http.PutAsJsonAsync($"/configuracion/arca/{ambiente}/certificado", datos));

    public Task<ResultadoApi<PruebaArcaDto>> ProbarArcaAsync(string ambiente) => ArcaAsync<PruebaArcaDto>($"/{ambiente}/probar");

    public Task<ResultadoApi<PruebaArcaDto>> FacturaDePruebaArcaAsync() => ArcaAsync<PruebaArcaDto>("/prueba");

    public Task<ResultadoApi<PruebaArcaDto>> SeguirNumeracionArcaAsync() => ArcaAsync<PruebaArcaDto>("/numeracion");

    public Task<ResultadoApi<EstadoArcaDto>> ActivarArcaAsync(bool activo) =>
        EnviarAsync<EstadoArcaDto>(() => http.PutAsync($"/configuracion/arca/activo?valor={(activo ? "true" : "false")}", null));

    public Task<ResultadoApi<EstadoArcaDto>> PedirCaePendientesAsync() => ArcaAsync<EstadoArcaDto>("/pendientes");

    private Task<ResultadoApi<T>> ArcaAsync<T>(string accion)
        where T : class => EnviarAsync<T>(() => http.PostAsync("/configuracion/arca" + accion, null));

    public Task<ResultadoApi<DatosEtiquetasDto>> EtiquetasAsync() => LeerAsync<DatosEtiquetasDto>("/etiquetas");

    public Task<ResultadoApi<FormatoEtiquetasDto>> GuardarFormatoEtiquetasAsync(FormatoEtiquetasDto formato) =>
        EnviarAsync<FormatoEtiquetasDto>(() => http.PutAsJsonAsync("/etiquetas/formato", formato));
}
