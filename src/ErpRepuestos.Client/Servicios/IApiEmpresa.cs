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
}

public sealed partial class ClienteApi : IApiEmpresa
{
    public Task<ResultadoApi<EmpresaDto>> EmpresaAsync() => LeerAsync<EmpresaDto>("/configuracion/empresa");

    public Task<ResultadoApi<EmpresaDto>> GuardarEmpresaAsync(EmpresaDto datos) =>
        EnviarAsync<EmpresaDto>(() => http.PutAsJsonAsync("/configuracion/empresa", datos));

    public Task<ResultadoApi<ParaImprimirDto>> ParaImprimirAsync(ClaseImpreso clase, Guid id) =>
        LeerAsync<ParaImprimirDto>($"/impresion/{clase.ToString().ToLowerInvariant()}/{id}");
}
