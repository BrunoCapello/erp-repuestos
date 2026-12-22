using ErpRepuestos.Contratos.Tesoreria;
using ErpRepuestos.Contratos.Ventas;

namespace ErpRepuestos.Client.Servicios;

public sealed partial class ClienteApi
{
    /// <summary>Cuentas corrientes de los proveedores.</summary>
    public ICuentas CuentasProveedores => new CuentasDeProveedores(this);

    public Task<ResultadoApi<IReadOnlyList<ChequeDto>>> CarteraParaPagarAsync() => LeerAsync<IReadOnlyList<ChequeDto>>("/compras/pagos/cartera");

    public Task<ResultadoApi<IReadOnlyList<ChequeraDto>>> ChequerasParaPagarAsync() => LeerAsync<IReadOnlyList<ChequeraDto>>("/compras/pagos/chequeras");

    private sealed class CuentasDeProveedores(ClienteApi api) : ICuentas
    {
        private readonly BuscadorProveedores buscador = new(api);

        public TextosCuentas Textos => TextosCuentas.Proveedores;

        public Task<ResultadoApi<CuentaElegida?>> PorCodigoAsync(string codigo) => buscador.PorCodigoAsync(codigo);

        public Task<ResultadoApi<IReadOnlyList<CuentaElegida>>> PorTextoAsync(string texto) => buscador.PorTextoAsync(texto);

        /// <param name="remitos">No se usa: los proveedores no tienen remitos cargados.</param>
        public Task<ResultadoApi<CuentaCorrienteDto>> CuentaAsync(Guid id, bool remitos, bool todas) =>
            api.LeerAsync<CuentaCorrienteDto>($"/compras/cuentas/{id}" + Consulta(("todas", todas)));

        public Task<ResultadoApi<MovimientosCuentaDto>> MovimientosAsync(Guid id, DateOnly? desde, DateOnly? hasta) =>
            api.LeerAsync<MovimientosCuentaDto>($"/compras/cuentas/{id}/movimientos" + Consulta(("desde", desde), ("hasta", hasta)));

        public Task<ResultadoApi<IReadOnlyList<DeudaDto>>> DeudasAsync(string? texto, bool vencidas) =>
            api.LeerAsync<IReadOnlyList<DeudaDto>>("/compras/deudas" + Consulta(("texto", texto), ("vencidas", vencidas)));

        public Task<ResultadoApi<ReciboDto>> RegistrarAsync(NuevoReciboDto recibo) => api.MandarAsync<ReciboDto>("/compras/pagos", recibo);

        public Task<ResultadoApi<IReadOnlyList<ReciboResumenDto>>> RecibosAsync(FiltroRecibosDto f) =>
            api.LeerAsync<IReadOnlyList<ReciboResumenDto>>("/compras/pagos" + Consulta(("desde", f.Desde), ("hasta", f.Hasta), ("codigo", f.Codigo), ("razonSocial", f.RazonSocial),
                ("cuit", f.Cuit), ("numero", f.Numero), ("anulados", f.Anulados)));

        public Task<ResultadoApi<ReciboDto>> ReciboAsync(Guid id) => api.LeerAsync<ReciboDto>($"/compras/pagos/{id}");

        public Task<ResultadoApi<ReciboDto>> AnularReciboAsync(Guid id, string motivo) =>
            api.MandarAsync<ReciboDto>($"/compras/pagos/{id}/anular", new AnularDto(motivo));
    }
}
