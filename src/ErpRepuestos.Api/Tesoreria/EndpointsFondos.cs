using System.Security.Claims;
using ErpRepuestos.Api.Seguridad;
using ErpRepuestos.Contratos.Tesoreria;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Infrastructure.Tesoreria;

namespace ErpRepuestos.Api.Tesoreria;

/// <summary>Cheques, bancos y caja, cada uno con su permiso. La lista de cuentas la ve cualquiera: se elige al cobrar.</summary>
public static class EndpointsFondos
{
    public static void MapearFondos(this IEndpointRouteBuilder app)
    {
        var cuentas = app.MapGroup("/cuentas-bancarias").RequireAuthorization();
        cuentas.MapGet("/", (bool? inactivas, ServicioBancos s, CancellationToken ct) => s.CuentasAsync(inactivas ?? false, ct));
        cuentas.MapPost("/", async (GuardarCuentaBancariaDto d, ServicioBancos s, CancellationToken ct) => Respuestas.De(await s.GuardarCuentaAsync(null, d, ct)))
            .RequireAuthorization(Permisos.BancosCuentas);
        cuentas.MapPut("/{id:guid}", async (Guid id, GuardarCuentaBancariaDto d, ServicioBancos s, CancellationToken ct) => Respuestas.De(await s.GuardarCuentaAsync(id, d, ct)))
            .RequireAuthorization(Permisos.BancosCuentas);

        app.MapGet("/chequeras", (bool? inactivas, ServicioBancos s, CancellationToken ct) => s.ChequerasAsync(inactivas ?? false, ct))
            .RequiereAlguno(Permisos.BancosCuentas, Permisos.ChequesPropios);
        var chequeras = app.MapGroup("/chequeras").RequireAuthorization(Permisos.BancosCuentas);
        chequeras.MapPost("/", async (GuardarChequeraDto d, ServicioBancos s, CancellationToken ct) => Respuestas.De(await s.GuardarChequeraAsync(null, d, ct)));
        chequeras.MapPut("/{id:guid}", async (Guid id, GuardarChequeraDto d, ServicioBancos s, CancellationToken ct) => Respuestas.De(await s.GuardarChequeraAsync(id, d, ct)));

        var cheques = app.MapGroup("/cheques").RequireAuthorization(Permisos.ChequesTerceros);
        cheques.MapGet("/", ([AsParameters] FiltroChequesDto f, ServicioCheques s, CancellationToken ct) => s.ListarAsync(f, ct));
        cheques.MapGet("/seguimiento", (string? numero, ServicioCheques s, CancellationToken ct) => s.SeguirAsync(numero, ct));
        cheques.MapGet("/{id:guid}/seguimiento", async (Guid id, ServicioCheques s, CancellationToken ct) =>
            await s.SeguirAsync(id, ct) is { } c ? Results.Ok(c) : Results.NotFound());
        cheques.MapPost("/", async (NuevoChequeDto d, ServicioCheques s, CancellationToken ct) => Respuestas.De(await s.IngresarAsync(d, ct)));
        cheques.MapPut("/{id:guid}", async (Guid id, GuardarChequeDto d, ServicioCheques s, CancellationToken ct) => Respuestas.De(await s.ModificarAsync(id, d, ct)));
        cheques.MapPost("/depositar", async (DepositarChequesDto d, ServicioCheques s, CancellationToken ct) => Respuestas.De(await s.DepositarAsync(d, ct)));
        cheques.MapPost("/{id:guid}/cartera", async (Guid id, ServicioCheques s, CancellationToken ct) => Respuestas.De(await s.VolverACarteraAsync(id, ct)));
        cheques.MapPost("/{id:guid}/rechazar", async (Guid id, RechazarChequeDto d, ServicioCheques s, CancellationToken ct) => Respuestas.De(await s.RechazarAsync(id, d, ct)));
        cheques.MapPost("/{id:guid}/deshacer-rechazo", async (Guid id, ServicioCheques s, CancellationToken ct) => Respuestas.De(await s.DeshacerRechazoAsync(id, ct)));

        // Las sucursales se eligen al cargar un cheque. El alta rápida la hace cualquiera que pueda recibir uno; el resto, quien configura.
        var bancos = app.MapGroup("/bancos").RequireAuthorization();
        bancos.MapGet("/{id:guid}/sucursales", (Guid id, bool? inactivas, ServicioSucursales s, CancellationToken ct) => s.ListarAsync(id, inactivas ?? false, ct));
        bancos.MapPost("/agregar", async (AgregarBancoDto d, ServicioSucursales s, CancellationToken ct) => Respuestas.De(await s.AgregarAsync(d, ct)))
            .RequiereAlguno(Permisos.ClientesVer, Permisos.FacturasCrear, Permisos.ChequesTerceros, Permisos.ConfiguracionEmpresa);
        bancos.MapPost("/{id:guid}/sucursales", async (Guid id, GuardarSucursalBancoDto d, ServicioSucursales s, CancellationToken ct) =>
            Respuestas.De(await s.GuardarAsync(id, null, d, ct))).RequireAuthorization(Permisos.ConfiguracionEmpresa);
        bancos.MapPut("/{id:guid}/sucursales/{sucursal:guid}", async (Guid id, Guid sucursal, GuardarSucursalBancoDto d, ServicioSucursales s, CancellationToken ct) =>
            Respuestas.De(await s.GuardarAsync(id, sucursal, d, ct))).RequireAuthorization(Permisos.ConfiguracionEmpresa);

        var propios = app.MapGroup("/cheques-propios").RequireAuthorization(Permisos.ChequesPropios);
        propios.MapGet("/", ([AsParameters] FiltroChequesPropiosDto f, ServicioBancos s, CancellationToken ct) => s.PropiosAsync(f, ct));
        propios.MapPost("/", async (NuevoChequePropioDto d, ServicioBancos s, CancellationToken ct) => Respuestas.De(await s.EmitirAsync(d, ct)));
        propios.MapPost("/{id:guid}/debitar", async (Guid id, DebitarChequeDto d, ServicioBancos s, CancellationToken ct) => Respuestas.De(await s.DebitarAsync(id, d.Fecha, ct)));
        propios.MapPost("/{id:guid}/pendiente", async (Guid id, ServicioBancos s, CancellationToken ct) => Respuestas.De(await s.VolverAPendienteAsync(id, ct)));
        propios.MapPost("/{id:guid}/rechazar", async (Guid id, AnularDto d, ServicioBancos s, CancellationToken ct) => Respuestas.De(await s.DarDeBajaAsync(id, true, d.Motivo, ct)));
        propios.MapPost("/{id:guid}/anular", async (Guid id, AnularDto d, ServicioBancos s, CancellationToken ct) => Respuestas.De(await s.DarDeBajaAsync(id, false, d.Motivo, ct)));

        // Sin cuenta es la caja. Un depósito o una extracción toca las dos cosas: alcanza con uno de los permisos.
        var fondos = app.MapGroup("/fondos").RequiereAlguno(Permisos.CajaDiaria, Permisos.BancosMovimientos);
        fondos.MapGet("/movimientos", async (Guid? cuentaId, DateOnly? desde, DateOnly? hasta, ClaimsPrincipal u, ServicioMovimientosFondos s, CancellationToken ct) =>
            u.Tiene(PermisoDe(cuentaId)) ? Results.Ok(await s.ListarAsync(cuentaId, desde, hasta, ct)) : Results.Forbid());
        fondos.MapPost("/movimientos", async (NuevoMovimientoFondosDto d, ClaimsPrincipal u, ServicioMovimientosFondos s, CancellationToken ct) =>
            d.Tipo is "Deposito" or "Extraccion" || u.Tiene(PermisoDe(d.CuentaId)) ? Respuestas.De(await s.CargarManualAsync(d, ct)) : Results.Forbid());
        fondos.MapPost("/movimientos/{id:guid}/anular", async (Guid id, ClaimsPrincipal u, ServicioMovimientosFondos s, CancellationToken ct) =>
            (await s.CuentasDeAsync(id, ct)) is not { Count: > 0 } cuentas ? Results.NotFound()
            : cuentas.Any(c => u.Tiene(PermisoDe(c))) ? Respuestas.De(await s.AnularAsync(id, ct)) : Results.Forbid());
    }

    private static string PermisoDe(Guid? cuentaId) => cuentaId is null ? Permisos.CajaDiaria : Permisos.BancosMovimientos;
}
