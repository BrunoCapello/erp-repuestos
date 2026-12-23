using System.Net.Http.Json;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Contratos.Tesoreria;
using ErpRepuestos.Contratos.Ventas;

namespace ErpRepuestos.Client.Servicios;

/// <summary>Cheques, bancos y caja.</summary>
public interface IApiFondos
{
    /// <summary>Los bancos que se ofrecen al cargar un cheque (tabla auxiliar).</summary>
    Task<ResultadoApi<IReadOnlyList<ItemTablaDto>>> BancosAsync();

    Task<ResultadoApi<IReadOnlyList<SucursalBancoDto>>> SucursalesBancoAsync(Guid bancoId, bool inactivas = false);

    /// <param name="id">null: una nueva.</param>
    Task<ResultadoApi<SucursalBancoDto>> GuardarSucursalBancoAsync(Guid bancoId, Guid? id, GuardarSucursalBancoDto datos);

    /// <summary>Alta rápida al cargar un cheque: el banco, la sucursal o los dos.</summary>
    Task<ResultadoApi<BancoAgregadoDto>> AgregarBancoAsync(AgregarBancoDto datos);

    Task<ResultadoApi<IReadOnlyList<CuentaBancariaDto>>> CuentasBancariasAsync(bool inactivas = false);

    /// <param name="id">null: una nueva.</param>
    Task<ResultadoApi<CuentaBancariaDto>> GuardarCuentaBancariaAsync(Guid? id, GuardarCuentaBancariaDto datos);

    Task<ResultadoApi<IReadOnlyList<ChequeraDto>>> ChequerasAsync(bool inactivas = false);

    Task<ResultadoApi<ChequeraDto>> GuardarChequeraAsync(Guid? id, GuardarChequeraDto datos);

    Task<ResultadoApi<IReadOnlyList<ChequeDto>>> ChequesAsync(FiltroChequesDto filtro);

    /// <param name="numero">Completo (banco, sucursal y número) o solo el número del cheque.</param>
    Task<ResultadoApi<IReadOnlyList<SeguimientoChequeDto>>> SeguirChequesAsync(string numero);

    Task<ResultadoApi<SeguimientoChequeDto>> SeguirChequeAsync(Guid id);

    Task<ResultadoApi<ChequeDto>> IngresarChequeAsync(NuevoChequeDto datos);

    Task<ResultadoApi<ChequeDto>> ModificarChequeAsync(Guid id, GuardarChequeDto datos);

    Task<ResultadoApi<IReadOnlyList<ChequeDto>>> DepositarChequesAsync(DepositarChequesDto datos);

    Task<ResultadoApi<ChequeDto>> VolverACarteraAsync(Guid id);

    Task<ResultadoApi<ChequeDto>> RechazarChequeAsync(Guid id, RechazarChequeDto datos);

    Task<ResultadoApi<ChequeDto>> DeshacerRechazoAsync(Guid id);

    Task<ResultadoApi<IReadOnlyList<ChequePropioDto>>> ChequesPropiosAsync(FiltroChequesPropiosDto filtro);

    Task<ResultadoApi<ChequePropioDto>> EmitirChequeAsync(NuevoChequePropioDto datos);

    Task<ResultadoApi<ChequePropioDto>> DebitarChequeAsync(Guid id, DateOnly? fecha);

    Task<ResultadoApi<ChequePropioDto>> ChequePropioAPendienteAsync(Guid id);

    /// <param name="rechazo">true: el banco no lo pagó. false: se anula.</param>
    Task<ResultadoApi<ChequePropioDto>> BajaChequePropioAsync(Guid id, bool rechazo, string motivo);

    /// <param name="cuentaId">null: la caja.</param>
    Task<ResultadoApi<MovimientosFondosDto>> MovimientosFondosAsync(Guid? cuentaId, DateOnly? desde, DateOnly? hasta);

    Task<ResultadoApi<MovimientosFondosDto>> CargarMovimientoAsync(NuevoMovimientoFondosDto datos);

    Task<ResultadoApi<bool>> AnularMovimientoAsync(Guid id);
}

public sealed partial class ClienteApi : IApiFondos
{
    public Task<ResultadoApi<IReadOnlyList<ItemTablaDto>>> BancosAsync() => ListarTablaAsync("Banco");

    public Task<ResultadoApi<IReadOnlyList<SucursalBancoDto>>> SucursalesBancoAsync(Guid bancoId, bool inactivas = false) =>
        LeerAsync<IReadOnlyList<SucursalBancoDto>>($"/bancos/{bancoId}/sucursales" + Consulta(("inactivas", inactivas)));

    public Task<ResultadoApi<SucursalBancoDto>> GuardarSucursalBancoAsync(Guid bancoId, Guid? id, GuardarSucursalBancoDto datos) =>
        GuardarAsync<SucursalBancoDto>($"/bancos/{bancoId}/sucursales", id, datos);

    public Task<ResultadoApi<BancoAgregadoDto>> AgregarBancoAsync(AgregarBancoDto datos) => MandarAsync<BancoAgregadoDto>("/bancos/agregar", datos);

    public Task<ResultadoApi<IReadOnlyList<CuentaBancariaDto>>> CuentasBancariasAsync(bool inactivas = false) =>
        LeerAsync<IReadOnlyList<CuentaBancariaDto>>("/cuentas-bancarias" + Consulta(("inactivas", inactivas)));

    public Task<ResultadoApi<CuentaBancariaDto>> GuardarCuentaBancariaAsync(Guid? id, GuardarCuentaBancariaDto datos) =>
        GuardarAsync<CuentaBancariaDto>("/cuentas-bancarias", id, datos);

    public Task<ResultadoApi<IReadOnlyList<ChequeraDto>>> ChequerasAsync(bool inactivas = false) =>
        LeerAsync<IReadOnlyList<ChequeraDto>>("/chequeras" + Consulta(("inactivas", inactivas)));

    public Task<ResultadoApi<ChequeraDto>> GuardarChequeraAsync(Guid? id, GuardarChequeraDto datos) => GuardarAsync<ChequeraDto>("/chequeras", id, datos);

    public Task<ResultadoApi<IReadOnlyList<ChequeDto>>> ChequesAsync(FiltroChequesDto f) => LeerAsync<IReadOnlyList<ChequeDto>>("/cheques" + Consulta(
        ("estado", f.Estado), ("numero", f.Numero), ("cuenta", f.Cuenta), ("banco", f.Banco), ("cliente", f.Cliente), ("destino", f.Destino),
        ("porFecha", f.PorFecha), ("desde", f.Desde), ("hasta", f.Hasta), ("diferido", f.Diferido), ("electronico", f.Electronico)));

    public Task<ResultadoApi<IReadOnlyList<SeguimientoChequeDto>>> SeguirChequesAsync(string numero) =>
        LeerAsync<IReadOnlyList<SeguimientoChequeDto>>("/cheques/seguimiento" + Consulta(("numero", numero)));

    public Task<ResultadoApi<SeguimientoChequeDto>> SeguirChequeAsync(Guid id) => LeerAsync<SeguimientoChequeDto>($"/cheques/{id}/seguimiento");

    public Task<ResultadoApi<ChequeDto>> IngresarChequeAsync(NuevoChequeDto datos) => MandarAsync<ChequeDto>("/cheques", datos);

    public Task<ResultadoApi<ChequeDto>> ModificarChequeAsync(Guid id, GuardarChequeDto datos) => GuardarAsync<ChequeDto>("/cheques", id, datos);

    public Task<ResultadoApi<IReadOnlyList<ChequeDto>>> DepositarChequesAsync(DepositarChequesDto datos) =>
        MandarAsync<IReadOnlyList<ChequeDto>>("/cheques/depositar", datos);

    public Task<ResultadoApi<ChequeDto>> VolverACarteraAsync(Guid id) => MandarAsync<ChequeDto>($"/cheques/{id}/cartera", null);

    public Task<ResultadoApi<ChequeDto>> RechazarChequeAsync(Guid id, RechazarChequeDto datos) => MandarAsync<ChequeDto>($"/cheques/{id}/rechazar", datos);

    public Task<ResultadoApi<ChequeDto>> DeshacerRechazoAsync(Guid id) => MandarAsync<ChequeDto>($"/cheques/{id}/deshacer-rechazo", null);

    public Task<ResultadoApi<IReadOnlyList<ChequePropioDto>>> ChequesPropiosAsync(FiltroChequesPropiosDto f) =>
        LeerAsync<IReadOnlyList<ChequePropioDto>>("/cheques-propios" + Consulta(
            ("historicos", f.Historicos), ("numeroDesde", f.NumeroDesde), ("numeroHasta", f.NumeroHasta), ("cuentaId", f.CuentaId), ("destinatario", f.Destinatario),
            ("porFecha", f.PorFecha), ("desde", f.Desde), ("hasta", f.Hasta), ("electronico", f.Electronico), ("rechazados", f.Rechazados), ("anulados", f.Anulados)));

    public Task<ResultadoApi<ChequePropioDto>> EmitirChequeAsync(NuevoChequePropioDto datos) => MandarAsync<ChequePropioDto>("/cheques-propios", datos);

    public Task<ResultadoApi<ChequePropioDto>> DebitarChequeAsync(Guid id, DateOnly? fecha) =>
        MandarAsync<ChequePropioDto>($"/cheques-propios/{id}/debitar", new DebitarChequeDto(fecha));

    public Task<ResultadoApi<ChequePropioDto>> ChequePropioAPendienteAsync(Guid id) => MandarAsync<ChequePropioDto>($"/cheques-propios/{id}/pendiente", null);

    public Task<ResultadoApi<ChequePropioDto>> BajaChequePropioAsync(Guid id, bool rechazo, string motivo) =>
        MandarAsync<ChequePropioDto>($"/cheques-propios/{id}/{(rechazo ? "rechazar" : "anular")}", new AnularDto(motivo));

    public Task<ResultadoApi<MovimientosFondosDto>> MovimientosFondosAsync(Guid? cuentaId, DateOnly? desde, DateOnly? hasta) =>
        LeerAsync<MovimientosFondosDto>("/fondos/movimientos" + Consulta(("cuentaId", cuentaId), ("desde", desde), ("hasta", hasta)));

    public Task<ResultadoApi<MovimientosFondosDto>> CargarMovimientoAsync(NuevoMovimientoFondosDto datos) => MandarAsync<MovimientosFondosDto>("/fondos/movimientos", datos);

    public Task<ResultadoApi<bool>> AnularMovimientoAsync(Guid id) => MandarAsync<bool>($"/fondos/movimientos/{id}/anular", null);

    /// <summary>POST si es nuevo, PUT si ya existe.</summary>
    private Task<ResultadoApi<T>> GuardarAsync<T>(string ruta, Guid? id, object datos) =>
        id is null ? MandarAsync<T>(ruta, datos) : EnviarAsync<T>(() => http.PutAsJsonAsync($"{ruta}/{id}", datos));
}
