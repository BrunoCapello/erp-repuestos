using ErpRepuestos.Contratos.Compras;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Contratos.Tesoreria;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Domain.Ventas;
using ErpRepuestos.Infrastructure.Articulos;
using ErpRepuestos.Infrastructure.Backups;
using ErpRepuestos.Infrastructure.Compras;
using ErpRepuestos.Infrastructure.Persistencia;
using ErpRepuestos.Infrastructure.Seguridad;
using ErpRepuestos.Infrastructure.Tesoreria;
using ErpRepuestos.Infrastructure.Ventas;
using Microsoft.EntityFrameworkCore;

namespace ErpRepuestos.Infrastructure.Configuracion;

/// <summary>
/// Los avisos de la pantalla de inicio. Cada uno sale de la misma consulta que su pantalla, así el número de acá y lo que se ve
/// al abrirla coinciden siempre, también en lo que muestra cada modo.
/// </summary>
public sealed class ServicioInicio(
    ServicioCotizacion cotizaciones, ServicioVentas ventas, ServicioCuentaCorriente cuentas, ServicioPagos pagos, ConsultasCompras compras,
    ServicioCheques cheques, ServicioBancos bancos, ServicioBackups backups, ErpDbContext contexto, IModoActual modo, TimeProvider reloj)
{
    /// <summary>Con cuántos días de anticipación se avisa que se va a debitar un cheque propio.</summary>
    public const int DiasDebito = 7;

    /// <param name="puede">Si el usuario tiene ese permiso: solo se avisa de lo que puede abrir.</param>
    public async Task<IReadOnlyList<AvisoInicioDto>> AvisosAsync(Func<string, bool> puede, CancellationToken ct = default)
    {
        var hoy = DateOnly.FromDateTime(reloj.GetLocalNow().DateTime);
        var avisos = new List<AvisoInicioDto>();
        void Agregar(string clave, int cantidad, decimal? importe = null)
        {
            if (cantidad > 0)
            {
                avisos.Add(new AvisoInicioDto(clave, cantidad, importe));
            }
        }

        if (puede(Permisos.ArticulosVer) && await cotizaciones.VigenteAsync(ct) is { } dolar)
        {
            avisos.Add(new AvisoInicioDto("Cotizacion", 1, dolar.Valor, dolar.Fecha));
        }

        if (puede(Permisos.ConfiguracionEmpresa))
        {
            var b = await backups.ObtenerAsync(ct);
            var dias = b.UltimoCorrecto is { } ultimo ? (int)(reloj.GetUtcNow() - ultimo).TotalDays : 0;
            if (b.UltimoCorrecto is null || b.UltimoError is not null || dias >= ServicioBackups.DiasParaAvisar)
            {
                avisos.Add(new AvisoInicioDto("Backup", dias, Fecha: b.UltimoCorrecto));
            }
        }

        if (puede(Permisos.ConfiguracionEmpresa) && modo.Modo != ModoTrabajo.Negro)
        {
            Agregar("SinCae", await contexto.Comprobantes.CountAsync(c => c.CaePendiente, ct));
        }

        if (puede(Permisos.PedidosCrear))
        {
            Agregar("PedidosPendientes", (await ventas.BuscarAsync(new FiltroComprobantesDto(Tipo: "NotaPedido", TamanoPagina: 1, SinFacturar: true), ct)).Total);
        }

        if (puede(Permisos.RemitosCrear))
        {
            Agregar("RemitosSinFacturar", (await ventas.BuscarAsync(new FiltroComprobantesDto(Tipo: "Remito", TamanoPagina: 1, SinFacturar: true), ct)).Total);
        }

        if (puede(Permisos.ClientesVer))
        {
            var deudas = await cuentas.DeudasAsync(null, null, soloVencidas: false, ct);
            Agregar("DeudaVencida", deudas.Count(d => Vencido(d) > 0), deudas.Sum(Vencido));
            Agregar("DeudaPorVencer", deudas.Count(d => d.VenceEn7Dias > 0), deudas.Sum(d => d.VenceEn7Dias));
        }

        if (puede(Permisos.ComprasPagos))
        {
            var vencidas = await pagos.DeudasAsync(null, soloVencidas: true, ct);
            Agregar("PagosVencidos", vencidas.Count, vencidas.Sum(Vencido));
        }

        if (puede(Permisos.ComprasOrdenes))
        {
            Agregar("OrdenesPendientes", (await compras.BuscarAsync(new FiltroComprasDto("OrdenCompra", Pendientes: true), ct)).Count);
            Agregar("Faltantes", (await compras.FaltantesAsync(null, false, ct)).Count);
        }

        if (puede(Permisos.ChequesTerceros))
        {
            var enCartera = await cheques.ListarAsync(new FiltroChequesDto("EnCartera", PorFecha: "Cheque", Hasta: hoy), ct);
            Agregar("ChequesParaDepositar", enCartera.Count, enCartera.Sum(c => c.Importe));
        }

        if (puede(Permisos.ChequesPropios))
        {
            var propios = await bancos.PropiosAsync(new FiltroChequesPropiosDto(PorFecha: "Cheque", Hasta: hoy.AddDays(DiasDebito)), ct);
            Agregar("ChequesPorDebitarse", propios.Count, propios.Sum(c => c.Importe));
        }

        return avisos;
    }

    private static decimal Vencido(DeudaDto d) => d.Hasta30 + d.Hasta60 + d.Hasta90 + d.Mas90;
}
