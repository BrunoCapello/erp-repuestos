using ErpRepuestos.Contratos.Tesoreria;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Infrastructure.Tesoreria;

namespace ErpRepuestos.Api.Tesoreria;

/// <summary>Cheques, bancos y caja: todo pide "bancos.gestionar", salvo la lista de cuentas, que se elige al cobrar.</summary>
public static class EndpointsFondos
{
    public static void MapearFondos(this IEndpointRouteBuilder app)
    {
        var cuentas = app.MapGroup("/cuentas-bancarias").RequireAuthorization();
        cuentas.MapGet("/", (bool? inactivas, ServicioBancos s, CancellationToken ct) => s.CuentasAsync(inactivas ?? false, ct));
        cuentas.MapPost("/", async (GuardarCuentaBancariaDto d, ServicioBancos s, CancellationToken ct) => Respuestas.De(await s.GuardarCuentaAsync(null, d, ct)))
            .RequireAuthorization(Permisos.BancosGestionar);
        cuentas.MapPut("/{id:guid}", async (Guid id, GuardarCuentaBancariaDto d, ServicioBancos s, CancellationToken ct) => Respuestas.De(await s.GuardarCuentaAsync(id, d, ct)))
            .RequireAuthorization(Permisos.BancosGestionar);

        var chequeras = app.MapGroup("/chequeras").RequireAuthorization(Permisos.BancosGestionar);
        chequeras.MapGet("/", (bool? inactivas, ServicioBancos s, CancellationToken ct) => s.ChequerasAsync(inactivas ?? false, ct));
        chequeras.MapPost("/", async (GuardarChequeraDto d, ServicioBancos s, CancellationToken ct) => Respuestas.De(await s.GuardarChequeraAsync(null, d, ct)));
        chequeras.MapPut("/{id:guid}", async (Guid id, GuardarChequeraDto d, ServicioBancos s, CancellationToken ct) => Respuestas.De(await s.GuardarChequeraAsync(id, d, ct)));

        var cheques = app.MapGroup("/cheques").RequireAuthorization(Permisos.BancosGestionar);
        cheques.MapGet("/", ([AsParameters] FiltroChequesDto f, ServicioCheques s, CancellationToken ct) => s.ListarAsync(f, ct));
        cheques.MapPost("/", async (NuevoChequeDto d, ServicioCheques s, CancellationToken ct) => Respuestas.De(await s.IngresarAsync(d, ct)));
        cheques.MapPut("/{id:guid}", async (Guid id, GuardarChequeDto d, ServicioCheques s, CancellationToken ct) => Respuestas.De(await s.ModificarAsync(id, d, ct)));
        cheques.MapPost("/depositar", async (DepositarChequesDto d, ServicioCheques s, CancellationToken ct) => Respuestas.De(await s.DepositarAsync(d, ct)));
        cheques.MapPost("/{id:guid}/cartera", async (Guid id, ServicioCheques s, CancellationToken ct) => Respuestas.De(await s.VolverACarteraAsync(id, ct)));
        cheques.MapPost("/{id:guid}/rechazar", async (Guid id, RechazarChequeDto d, ServicioCheques s, CancellationToken ct) => Respuestas.De(await s.RechazarAsync(id, d, ct)));
        cheques.MapPost("/{id:guid}/deshacer-rechazo", async (Guid id, ServicioCheques s, CancellationToken ct) => Respuestas.De(await s.DeshacerRechazoAsync(id, ct)));

        var propios = app.MapGroup("/cheques-propios").RequireAuthorization(Permisos.BancosGestionar);
        propios.MapGet("/", ([AsParameters] FiltroChequesPropiosDto f, ServicioBancos s, CancellationToken ct) => s.PropiosAsync(f, ct));
        propios.MapPost("/", async (NuevoChequePropioDto d, ServicioBancos s, CancellationToken ct) => Respuestas.De(await s.EmitirAsync(d, ct)));
        propios.MapPost("/{id:guid}/debitar", async (Guid id, DebitarChequeDto d, ServicioBancos s, CancellationToken ct) => Respuestas.De(await s.DebitarAsync(id, d.Fecha, ct)));
        propios.MapPost("/{id:guid}/pendiente", async (Guid id, ServicioBancos s, CancellationToken ct) => Respuestas.De(await s.VolverAPendienteAsync(id, ct)));
        propios.MapPost("/{id:guid}/rechazar", async (Guid id, AnularDto d, ServicioBancos s, CancellationToken ct) => Respuestas.De(await s.DarDeBajaAsync(id, true, d.Motivo, ct)));
        propios.MapPost("/{id:guid}/anular", async (Guid id, AnularDto d, ServicioBancos s, CancellationToken ct) => Respuestas.De(await s.DarDeBajaAsync(id, false, d.Motivo, ct)));

        var fondos = app.MapGroup("/fondos").RequireAuthorization(Permisos.BancosGestionar);
        fondos.MapGet("/movimientos", (Guid? cuentaId, DateOnly? desde, DateOnly? hasta, ServicioMovimientosFondos s, CancellationToken ct) => s.ListarAsync(cuentaId, desde, hasta, ct));
        fondos.MapPost("/movimientos", async (NuevoMovimientoFondosDto d, ServicioMovimientosFondos s, CancellationToken ct) => Respuestas.De(await s.CargarManualAsync(d, ct)));
        fondos.MapPost("/movimientos/{id:guid}/anular", async (Guid id, ServicioMovimientosFondos s, CancellationToken ct) => Respuestas.De(await s.AnularAsync(id, ct)));
    }
}
