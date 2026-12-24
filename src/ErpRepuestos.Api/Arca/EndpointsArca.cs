using ErpRepuestos.Api.Tesoreria;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Domain.Configuracion;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Infrastructure.Arca;

namespace ErpRepuestos.Api.Arca;

/// <summary>La configuración de la factura electrónica. El certificado y su clave entran, pero ninguna respuesta los devuelve.</summary>
public static class EndpointsArca
{
    public static void MapearArca(this IEndpointRouteBuilder app)
    {
        var arca = app.MapGroup("/configuracion/arca").RequireAuthorization(Permisos.ConfiguracionEmpresa);
        arca.MapGet("/", (ServicioArca s, CancellationToken ct) => s.ObtenerAsync(ct));
        arca.MapPut("/activo", async (bool valor, ServicioArca s, CancellationToken ct) => Respuestas.De(await s.ActivarAsync(valor, ct)));
        arca.MapPost("/numeracion", async (ServicioArca s, CancellationToken ct) => Respuestas.De(await s.SeguirNumeracionAsync(ct)));
        arca.MapPost("/prueba", async (ServicioArca s, CancellationToken ct) => Respuestas.De(await s.FacturaDePruebaAsync(ct)));
        arca.MapPost("/pendientes", async (ServicioArca s, CancellationToken ct) =>
        {
            await s.PedirPendientesAsync(TimeSpan.FromSeconds(8), ct);
            return await s.ObtenerAsync(ct);
        });

        var ambiente = arca.MapGroup("/{ambiente}");
        ambiente.MapPost("/pedido", async (AmbienteArca ambiente, ServicioArca s, CancellationToken ct) => Respuestas.De(await s.CrearPedidoAsync(ambiente, ct)));
        ambiente.MapPut("/certificado", async (AmbienteArca ambiente, CargarCertificadoDto datos, ServicioArca s, CancellationToken ct) =>
            Respuestas.De(await s.CargarCertificadoAsync(ambiente, datos, ct)));
        ambiente.MapDelete("/certificado", async (AmbienteArca ambiente, ServicioArca s, CancellationToken ct) => Respuestas.De(await s.BorrarCertificadoAsync(ambiente, ct)));
        ambiente.MapPost("/probar", async (AmbienteArca ambiente, ServicioArca s, CancellationToken ct) => Respuestas.De(await s.ProbarAsync(ambiente, ct)));
    }
}
