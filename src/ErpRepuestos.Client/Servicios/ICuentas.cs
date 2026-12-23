using ErpRepuestos.Client.VistaModelos;
using ErpRepuestos.Contratos.Tesoreria;

namespace ErpRepuestos.Client.Servicios;

/// <summary>El cliente (o proveedor) elegido en una pantalla de cuenta corriente.</summary>
public sealed record CuentaElegida(Guid Id, string Codigo, string RazonSocial, string? Cuit, string? NombreFantasia = null, string? Localidad = null);

/// <summary>De dónde salen los clientes o los proveedores que se eligen con la barra.</summary>
public interface IBuscadorCuentas
{
    /// <summary>Los activos que coinciden. Si el texto es un código, solo ese.</summary>
    Task<ResultadoApi<IReadOnlyList<CuentaElegida>>> BuscarAsync(string texto);
}

/// <summary>Los textos que cambian según la cuenta sea de un cliente (se cobra) o de un proveedor (se paga).</summary>
public sealed record TextosCuentas(
    bool DeProveedores, string Cuenta, string Movimientos, string Deudas, string Planilla, string Titular, string Boton, string Persona, string Recibo, string ACuenta)
{
    public static TextosCuentas Clientes { get; } = new(false, Titulos.CuentaCorriente, Titulos.MovimientosCuenta, Titulos.DeudasClientes, Titulos.PlanillaCobros,
        "Cliente", "Cobro", "Cobrador", "Recibo", "Actualizar pagos reparte lo cargado: primero lo que vence antes. Lo que supere la deuda queda a cuenta.");

    public static TextosCuentas Proveedores { get; } = new(true, Titulos.CuentaProveedores, Titulos.MovimientosProveedor, Titulos.DeudasProveedores, Titulos.PlanillaPagos,
        "Proveedor", "Pago", "Responsable", "Pago", "Actualizar pagos reparte lo cargado: primero lo que vence antes. Lo que supere la deuda queda a favor nuestro.");
}

/// <summary>Cuentas corrientes con sus cobranzas. Las pantallas no saben si son de clientes o de proveedores.</summary>
public interface ICuentas : IBuscadorCuentas
{
    TextosCuentas Textos { get; }

    Task<ResultadoApi<CuentaCorrienteDto>> CuentaAsync(Guid id, bool remitos, bool todas);

    Task<ResultadoApi<MovimientosCuentaDto>> MovimientosAsync(Guid id, DateOnly? desde, DateOnly? hasta);

    Task<ResultadoApi<IReadOnlyList<DeudaDto>>> DeudasAsync(string? texto, bool vencidas);

    /// <summary>Graba el cobro (o el pago).</summary>
    Task<ResultadoApi<ReciboDto>> RegistrarAsync(NuevoReciboDto recibo);

    Task<ResultadoApi<IReadOnlyList<ReciboResumenDto>>> RecibosAsync(FiltroRecibosDto filtro);

    Task<ResultadoApi<ReciboDto>> ReciboAsync(Guid id);

    Task<ResultadoApi<ReciboDto>> AnularReciboAsync(Guid id, string motivo);
}
