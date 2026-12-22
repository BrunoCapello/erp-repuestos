using System.Net.Http.Json;
using ErpRepuestos.Contratos.Tesoreria;
using ErpRepuestos.Contratos.Ventas;

namespace ErpRepuestos.Client.Servicios;

public sealed partial class ClienteApi
{
    /// <summary>Cuentas corrientes de los clientes.</summary>
    public ICuentas CuentasClientes => new Cuentas(this);

    private sealed class Cuentas(ClienteApi api) : ICuentas
    {
        public TextosCuentas Textos => TextosCuentas.Clientes;

        public async Task<ResultadoApi<CuentaElegida?>> PorCodigoAsync(string codigo)
        {
            var r = await api.ObtenerClientePorCodigoAsync(codigo);
            return !r.Correcto ? ResultadoApi<CuentaElegida?>.Falla(r.Error!)
                : ResultadoApi<CuentaElegida?>.Ok(r.Valor is { } c ? new CuentaElegida(c.Id, c.Codigo, c.RazonSocial, c.Cuit) : null);
        }

        public async Task<ResultadoApi<IReadOnlyList<CuentaElegida>>> PorTextoAsync(string texto)
        {
            var r = await api.BuscarClientesVentaAsync(texto);
            return !r.Correcto ? ResultadoApi<IReadOnlyList<CuentaElegida>>.Falla(r.Error!)
                : ResultadoApi<IReadOnlyList<CuentaElegida>>.Ok(r.Valor!.Items.Select(c => new CuentaElegida(c.Id, c.Codigo, c.RazonSocial, c.Cuit)).ToList());
        }

        public Task<ResultadoApi<CuentaCorrienteDto>> CuentaAsync(Guid id, bool remitos, bool todas) =>
            api.LeerAsync<CuentaCorrienteDto>($"/cuenta-corriente/clientes/{id}" + Consulta(("remitos", remitos), ("todas", todas)));

        public Task<ResultadoApi<MovimientosCuentaDto>> MovimientosAsync(Guid id, DateOnly? desde, DateOnly? hasta) =>
            api.LeerAsync<MovimientosCuentaDto>($"/cuenta-corriente/clientes/{id}/movimientos" + Consulta(("desde", desde), ("hasta", hasta)));

        public Task<ResultadoApi<IReadOnlyList<DeudaDto>>> DeudasAsync(string? texto, bool vencidas) =>
            api.LeerAsync<IReadOnlyList<DeudaDto>>("/cuenta-corriente/deudas" + Consulta(("texto", texto), ("vencidas", vencidas)));

        public Task<ResultadoApi<ReciboDto>> RegistrarAsync(NuevoReciboDto recibo) => api.MandarAsync<ReciboDto>("/recibos", recibo);

        public Task<ResultadoApi<IReadOnlyList<ReciboResumenDto>>> RecibosAsync(FiltroRecibosDto f) =>
            api.LeerAsync<IReadOnlyList<ReciboResumenDto>>("/recibos" + Consulta(("desde", f.Desde), ("hasta", f.Hasta), ("codigo", f.Codigo), ("razonSocial", f.RazonSocial),
                ("cuit", f.Cuit), ("numero", f.Numero), ("anulados", f.Anulados)));

        public Task<ResultadoApi<ReciboDto>> ReciboAsync(Guid id) => api.LeerAsync<ReciboDto>($"/recibos/{id}");

        public Task<ResultadoApi<ReciboDto>> AnularReciboAsync(Guid id, string motivo) =>
            api.MandarAsync<ReciboDto>($"/recibos/{id}/anular", new AnularDto(motivo));
    }

    private Task<ResultadoApi<T>> LeerAsync<T>(string ruta) => EnviarAsync<T>(() => http.GetAsync(ruta));

    private Task<ResultadoApi<T>> MandarAsync<T>(string ruta, object? datos) => EnviarAsync<T>(() => http.PostAsJsonAsync(ruta, datos));
}
