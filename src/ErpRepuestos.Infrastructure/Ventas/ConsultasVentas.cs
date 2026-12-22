using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Domain.Ventas;
using ErpRepuestos.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace ErpRepuestos.Infrastructure.Ventas;

/// <summary>Consulta de ventas (Ctrl+F10): lo vendido entre dos fechas, con resúmenes. No incluye notas de pedido ni remitos.</summary>
public sealed class ConsultasVentas(ErpDbContext contexto, IModoActual modo, TimeProvider reloj)
{
    /// <summary>Comprobantes que se listan; los totales son siempre de todo lo filtrado.</summary>
    public const int MaximoComprobantes = 2000;

    public async Task<ConsultaVentasDto> ConsultarAsync(FiltroConsultaVentasDto filtro, CancellationToken ct = default)
    {
        var hoy = DateOnly.FromDateTime(reloj.GetLocalNow().DateTime);
        var desde = filtro.Desde ?? hoy;
        var hasta = filtro.Hasta ?? hoy;
        var consulta = contexto.Comprobantes.AsNoTracking().Visibles(modo.Modo)
            .Where(c => c.Tipo == TipoComprobante.Factura || c.Tipo == TipoComprobante.NotaCredito || c.Tipo == TipoComprobante.NotaDebito)
            .Where(c => c.Fecha >= desde && c.Fecha <= hasta);
        if (Enum.TryParse<Circuito>(filtro.Circuito, out var circuito))
        {
            consulta = consulta.Where(c => c.Circuito == circuito);
        }

        if (!string.IsNullOrWhiteSpace(filtro.CodigoCliente))
        {
            var codigo = filtro.CodigoCliente.Trim();
            consulta = consulta.Where(c => c.ClienteCodigo == codigo);
        }

        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            var patron = Busqueda.Contiene(filtro.Texto);
            consulta = consulta.Where(c => EF.Functions.ILike(c.RazonSocial, patron, "\\"));
        }

        if (!string.IsNullOrWhiteSpace(filtro.Vendedor))
        {
            consulta = consulta.Where(c => c.Vendedor == filtro.Vendedor);
        }

        var totales = await consulta.GroupBy(_ => 1)
            .Select(g => new
            {
                Cantidad = g.Count(),
                Neto = g.Sum(c => c.Neto),
                Iva21 = g.Sum(c => c.Iva21),
                Iva105 = g.Sum(c => c.Iva105),
                Exento = g.Sum(c => c.Exento),
                Internos = g.Sum(c => c.ImpuestosInternos),
                Total = g.Sum(c => c.Total),
            })
            .FirstOrDefaultAsync(ct);

        var filas = await consulta.OrderByDescending(c => c.Fecha).ThenByDescending(c => c.RegistradoEn).Take(MaximoComprobantes)
            .Select(c => new
            {
                c.Id, c.Circuito, c.Tipo, c.Letra, c.PuntoVenta, c.Numero, c.Fecha, c.ClienteCodigo, c.RazonSocial, c.Cuit, c.Vendedor,
                c.CondicionVenta, c.Neto, c.Iva21, c.Iva105, c.Exento, c.ImpuestosInternos, c.Total,
            })
            .ToListAsync(ct);

        // El renglón guarda su neto antes del descuento general: se le aplica acá.
        var porArticulo = await consulta.SelectMany(c => c.Items, (c, i) => new
            {
                i.Codigo,
                i.Descripcion,
                i.Cantidad,
                Neto = i.TotalNeto * (1 - c.DescuentoPorcentaje / 100m),
                i.AlicuotaIva,
                i.ImpuestoInterno,
            })
            .GroupBy(x => new { x.Codigo, x.AlicuotaIva, x.ImpuestoInterno })
            .Select(g => new { g.Key, Descripcion = g.Max(x => x.Descripcion)!, Cantidad = g.Sum(x => x.Cantidad), Neto = g.Sum(x => x.Neto) })
            .ToListAsync(ct);
        var porCliente = await consulta.GroupBy(c => c.ClienteCodigo)
            .Select(g => new { Codigo = g.Key, Nombre = g.Max(c => c.RazonSocial)!, Cantidad = g.Count(), Neto = g.Sum(c => c.Neto + c.Exento), Total = g.Sum(c => c.Total) })
            .ToListAsync(ct);
        var porVendedor = await consulta.GroupBy(c => c.Vendedor)
            .Select(g => new { Usuario = g.Key, Cantidad = g.Count(), Neto = g.Sum(c => c.Neto + c.Exento), Total = g.Sum(c => c.Total) })
            .ToListAsync(ct);
        var porMedio = await consulta.SelectMany(c => c.Pagos).GroupBy(p => p.Medio)
            .Select(g => new { Medio = g.Key, Cantidad = g.Count(), Total = g.Sum(p => p.Importe) })
            .ToListAsync(ct);
        var usuarios = await contexto.Users.AsNoTracking().Select(u => new { u.UserName, u.NombreCompleto, u.Comision }).ToListAsync(ct);

        return new ConsultaVentasDto(
            filas.Select(c => new VentaDto(c.Id, c.Tipo.Nombre(c.Circuito), Comprobante.FormatoNumero(c.Tipo, c.Letra, c.PuntoVenta, c.Numero), c.Fecha,
                c.ClienteCodigo, c.RazonSocial, c.Cuit, c.Vendedor, c.CondicionVenta.ToString(), c.Neto, c.Iva21, c.Iva105, c.Exento,
                c.ImpuestosInternos, c.Total)).ToList(),
            totales?.Cantidad ?? 0, totales?.Neto ?? 0, totales?.Iva21 ?? 0, totales?.Iva105 ?? 0, totales?.Exento ?? 0,
            totales?.Internos ?? 0, totales?.Total ?? 0,
            porArticulo.GroupBy(x => x.Key.Codigo ?? x.Descripcion)
                .Select(g => new GrupoVentaDto(g.First().Key.Codigo, g.First().Descripcion, g.Sum(x => x.Cantidad),
                    Redondear(g.Sum(x => x.Neto)),
                    Redondear(g.Sum(x => x.Neto * (1 + (x.Key.AlicuotaIva.Porcentaje() + x.Key.ImpuestoInterno) / 100m)))))
                .OrderByDescending(g => g.Total).ToList(),
            porCliente.OrderByDescending(x => x.Total).Select(x => new GrupoVentaDto(x.Codigo, x.Nombre, x.Cantidad, x.Neto, x.Total)).ToList(),
            porVendedor.OrderByDescending(x => x.Total).Select(x =>
            {
                var u = usuarios.FirstOrDefault(u => u.UserName == x.Usuario);
                return new GrupoVentaDto(x.Usuario, u?.NombreCompleto ?? x.Usuario, x.Cantidad, x.Neto, x.Total,
                    u?.Comision is { } comision ? Redondear(x.Neto * comision / 100m) : null);
            }).ToList(),
            porMedio.OrderByDescending(x => x.Total).Select(x => new GrupoVentaDto(null, x.Medio.Nombre(), x.Cantidad, null, x.Total)).ToList());
    }

    private static decimal Redondear(decimal importe) => CalculadoraComprobante.Redondear(importe);
}

internal static class ExtensionesConsulta
{
    /// <summary>Lo que se puede ver según el modo: blanco y negro, cada uno lo suyo; gris, los dos.</summary>
    public static IQueryable<Comprobante> Visibles(this IQueryable<Comprobante> comprobantes, ModoTrabajo modo) => modo switch
    {
        ModoTrabajo.Blanco => comprobantes.Where(c => c.Circuito == Circuito.Blanco),
        ModoTrabajo.Negro => comprobantes.Where(c => c.Circuito == Circuito.Negro),
        _ => comprobantes,
    };
}

internal static class Busqueda
{
    /// <summary>"_" y "\\" se buscan como letras; "%" queda como comodín.</summary>
    public static string Escapar(string texto) => texto.Replace("\\", "\\\\").Replace("_", "\\_");

    public static string Contiene(string texto) => $"%{Escapar(texto.Trim())}%";
}
