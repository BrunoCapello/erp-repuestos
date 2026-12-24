using System.Security.Cryptography.X509Certificates;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Domain.Clientes;
using ErpRepuestos.Domain.Configuracion;
using ErpRepuestos.Domain.Ventas;
using ErpRepuestos.Infrastructure.Comun;
using ErpRepuestos.Infrastructure.Configuracion;
using ErpRepuestos.Infrastructure.Persistencia;
using ErpRepuestos.Infrastructure.Ventas;
using Microsoft.EntityFrameworkCore;

namespace ErpRepuestos.Infrastructure.Arca;

/// <summary>El CAE de las facturas y la configuración para pedirlo.</summary>
public sealed class ServicioArca(
    ErpDbContext contexto, ClienteArca cliente, AlmacenArca almacen, OpcionesArca opciones, OpcionesVentas ventas, EstadoConexionArca conexion,
    ServicioPuntosVenta puntos, TimeProvider reloj)
{
    /// <summary>ARCA autoriza productos con hasta estos días de atraso.</summary>
    private const int DiasParaAutorizar = 5;

    private static readonly (TipoComprobante Tipo, string Letra)[] Series =
    [
        (TipoComprobante.Factura, "A"), (TipoComprobante.Factura, "B"), (TipoComprobante.NotaCredito, "A"),
        (TipoComprobante.NotaCredito, "B"), (TipoComprobante.NotaDebito, "A"), (TipoComprobante.NotaDebito, "B"),
    ];

    // ---------- Pedir el CAE ----------

    public Task<bool> PideCaeAsync(CancellationToken ct) => contexto.ConfiguracionesArca.AnyAsync(c => c.PideCae, ct);

    /// <summary>
    /// Le pone el CAE al comprobante, o lo deja esperando si ARCA no contesta. No guarda.
    /// </summary>
    /// <returns>El motivo si ARCA lo rechazó.</returns>
    public async Task<string?> AutorizarAsync(Comprobante c, CancellationToken ct)
    {
        if (await contexto.Comprobantes.AnyAsync(o => o.CaePendiente && o.Id != c.Id && o.Circuito == c.Circuito && o.Tipo == c.Tipo
            && o.Letra == c.Letra && o.PuntoVenta == c.PuntoVenta && o.Numero < c.Numero, ct))
        {
            Esperar(c, "Hay uno anterior que todavía espera el CAE.");
            return null;
        }

        if (conexion.Caida(reloj.GetUtcNow()))
        {
            Esperar(c, "ARCA no responde.");
            return null;
        }

        using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limite.CancelAfter(TimeSpan.FromSeconds(opciones.SegundosEspera));
        try
        {
            if (await CuitAsync(ct) is not { } cuit)
            {
                return "Falta el CUIT en los datos de la empresa.";
            }

            var pedido = await ArmarAsync(c, ct);
            var otorgado = await RecuperarAsync(cuit, pedido, limite.Token) ?? await PedirAsync(cuit, pedido, limite.Token);
            (c.Cae, c.CaeVencimiento, c.CaePendiente, c.MensajeArca) = (otorgado.Cae, otorgado.Vence, false, Cortar(otorgado.Observaciones));
            conexion.Anduvo();
            return null;
        }
        catch (ArcaRechazoException e)
        {
            conexion.Anduvo();
            return e.Message;
        }
        catch (ArcaSinConexionException e)
        {
            conexion.Fallo(reloj.GetUtcNow());
            Esperar(c, e.Message);
            return null;
        }
    }

    /// <summary>
    /// Compara la numeración antes de pedir. Si ARCA ya autorizó este mismo comprobante y se había perdido la respuesta, devuelve ese CAE.
    /// </summary>
    private async Task<CaeOtorgado?> RecuperarAsync(string cuit, PedidoCae p, CancellationToken ct)
    {
        const AmbienteArca real = AmbienteArca.Produccion;
        var ultimo = await cliente.UltimoAsync(real, cuit, p.PuntoVenta, p.Tipo, ct);
        if (ultimo == p.Numero - 1)
        {
            return null;
        }

        if (ultimo < p.Numero - 1)
        {
            throw new ArcaRechazoException(
                $"Acá sigue el número {p.Numero}, pero el último de ARCA es el {ultimo}. Corregilo en Configuración, Factura electrónica, \"Seguir la numeración de ARCA\".");
        }

        if (await cliente.ConsultarAsync(real, cuit, p.PuntoVenta, p.Tipo, p.Numero, ct) is { } hecho
            && hecho.Total == p.Total && hecho.DocTipo == p.DocTipo && hecho.DocNumero == p.DocNumero && hecho.Fecha == p.Fecha)
        {
            return new CaeOtorgado(hecho.Cae, hecho.Vence, null);
        }

        throw new ArcaRechazoException(
            $"El número {p.Numero} ya está usado en ARCA por otro comprobante (el último es el {ultimo}). ¿Se facturó desde otro sistema con el mismo punto de venta? "
            + "Corregilo en Configuración, Factura electrónica, \"Seguir la numeración de ARCA\".");
    }

    private Task<CaeOtorgado> PedirAsync(string cuit, PedidoCae p, CancellationToken ct) => cliente.SolicitarAsync(AmbienteArca.Produccion, cuit, p, ct);

    private static void Esperar(Comprobante c, string motivo) => (c.CaePendiente, c.MensajeArca) = (true, Cortar(motivo));

    /// <summary>Pide el CAE de los que quedaron esperando, en orden. Si uno falla, los que siguen de su numeración esperan.</summary>
    /// <param name="tope">Hasta cuándo seguir: al facturar no se puede hacer esperar a que salgan todos.</param>
    /// <returns>Cuántos se autorizaron.</returns>
    public async Task<int> PedirPendientesAsync(TimeSpan? tope = null, CancellationToken ct = default)
    {
        var empezo = reloj.GetTimestamp();
        var ids = await contexto.Comprobantes.AsNoTracking().Where(c => c.CaePendiente)
            .OrderBy(c => c.Tipo).ThenBy(c => c.Letra).ThenBy(c => c.PuntoVenta).ThenBy(c => c.Numero).Select(c => c.Id).ToListAsync(ct);
        var hechos = 0;
        foreach (var id in ids)
        {
            if (reloj.GetElapsedTime(empezo) > tope)
            {
                break;
            }

            await using var transaccion = await contexto.Database.BeginTransactionAsync(ct);

            // Bloqueado: el automático y el botón podrían pedirlo a la vez.
            var c = await contexto.Comprobantes.FromSql($"SELECT * FROM comprobantes WHERE id = {id} FOR UPDATE").SingleOrDefaultAsync(ct);
            if (c is { CaePendiente: true })
            {
                await ActualizarReceptorAsync(c, ct);
                var fecha = c.Fecha;
                var hoy = DateOnly.FromDateTime(reloj.GetLocalNow().DateTime);
                if (fecha < hoy.AddDays(-DiasParaAutorizar))
                {
                    c.Fecha = hoy;
                }

                if (await AutorizarAsync(c, ct) is { } rechazo)
                {
                    c.MensajeArca = Cortar(rechazo);
                }

                if (c.CaePendiente)
                {
                    c.Fecha = fecha;
                }
                else if (c.Fecha != fecha)
                {
                    c.MensajeArca = Cortar($"Se había hecho el {fecha:dd/MM/yyyy}: ARCA no autoriza con más de {DiasParaAutorizar} días de atraso y salió con la fecha de hoy. {c.MensajeArca}".Trim());
                }

                hechos += c.CaePendiente ? 0 : 1;
                await contexto.SaveChangesAsync(CancellationToken.None);
            }

            await transaccion.CommitAsync(CancellationToken.None);
            contexto.ChangeTracker.Clear();
        }

        return hechos;
    }

    /// <summary>
    /// Todavía no es una factura válida: si ARCA la rechazó por el CUIT, se corrige en la ficha del cliente y vuelve a salir con el corregido.
    /// </summary>
    private async Task ActualizarReceptorAsync(Comprobante c, CancellationToken ct)
    {
        var ficha = await contexto.Clientes.AsNoTracking().Where(x => x.Id == c.ClienteId).Select(x => new { x.Cuit, x.CondicionIva }).FirstOrDefaultAsync(ct);
        if (ficha is not null && TipoComprobanteExtensiones.Letra(ficha.CondicionIva) == c.Letra)
        {
            (c.Cuit, c.CondicionIva) = (ficha.Cuit, ficha.CondicionIva);
        }
    }

    // ---------- Pasar el comprobante a lo que pide ARCA ----------

    private async Task<PedidoCae> ArmarAsync(Comprobante c, CancellationToken ct)
    {
        if (c.Letra == "A" && c.Cuit is not { Length: 11 })
        {
            throw new ArcaRechazoException("La factura A necesita el CUIT del cliente: cargalo en su ficha.");
        }

        var (docTipo, docNumero) = CodigosArca.Documento(c.Cuit, await contexto.Clientes.Where(x => x.Id == c.ClienteId).Select(x => x.Documento).FirstOrDefaultAsync(ct));
        (int, int, long, DateOnly)? asociado = null;
        (DateOnly, DateOnly)? periodo = null;
        if (c.Tipo != TipoComprobante.Factura)
        {
            var original = c.ComprobanteAsociadoId is not { } id ? null : await contexto.Comprobantes.AsNoTracking().Where(o => o.Id == id)
                .Select(o => new { o.Tipo, o.Letra, o.PuntoVenta, o.Numero, o.Fecha }).FirstOrDefaultAsync(ct);
            if (original is not null && !original.Tipo.EsPendienteDeFacturar())
            {
                asociado = (CodigosArca.Tipo(original.Tipo, original.Letra), original.PuntoVenta, original.Numero, original.Fecha);
            }
            else
            {
                // Sin una factura puntual, ARCA pide el período al que corresponde: el mes de la nota.
                periodo = (new DateOnly(c.Fecha.Year, c.Fecha.Month, 1), c.Fecha);
            }
        }

        var (neto, iva21, iva105) = (Math.Abs(c.Neto), Math.Abs(c.Iva21), Math.Abs(c.Iva105));
        return new PedidoCae(
            CodigosArca.Tipo(c.Tipo, c.Letra), c.PuntoVenta, c.Numero, c.Fecha, docTipo, docNumero, CodigosArca.Condicion(c.CondicionIva),
            Math.Abs(c.Total), neto, Math.Abs(c.Exento), iva21 + iva105, Math.Abs(c.ImpuestosInternos), Alicuotas(neto, iva21, iva105), asociado, periodo);
    }

    /// <summary>
    /// El neto de cada alícuota. El comprobante guarda el neto junto y el IVA separado, así que con las dos alícuotas se busca,
    /// alrededor de lo que da la división, la partición en la que los dos IVA cierran.
    /// </summary>
    internal static List<(int Id, decimal Base, decimal Importe)> Alicuotas(decimal neto, decimal iva21, decimal iva105)
    {
        const int id21 = 5;
        const int id105 = 4;
        if (neto == 0)
        {
            return [];
        }

        if (iva105 == 0)
        {
            return [(id21, neto, iva21)];
        }

        if (iva21 == 0)
        {
            return [(id105, neto, iva105)];
        }

        var cerca = CalculadoraComprobante.Redondear(iva105 / 0.105m);
        var base105 = Enumerable.Range(-10, 21).Select(n => cerca + n / 100m)
            .MinBy(b => Math.Max(Math.Abs(b * 0.105m - iva105), Math.Abs((neto - b) * 0.21m - iva21)));
        return [(id21, neto - base105, iva21), (id105, base105, iva105)];
    }

    // ---------- Configuración ----------

    public async Task<EstadoArcaDto> ObtenerAsync(CancellationToken ct = default)
    {
        var pendientes = await contexto.Comprobantes.AsNoTracking().Where(c => c.CaePendiente).OrderBy(c => c.RegistradoEn).ToListAsync(ct);
        return new EstadoArcaDto(await PideCaeAsync(ct), await CuitAsync(ct), await contexto.PuntoVentaAsync(ventas, Circuito.Blanco, ct),
            Certificado(AmbienteArca.Produccion), Certificado(AmbienteArca.Homologacion),
            pendientes.Select(c => new PendienteCaeDto(c.Id, c.NumeroCompleto, c.Fecha, c.RazonSocial, c.Total, c.MensajeArca)).ToList());
    }

    private CertificadoArcaDto? Certificado(AmbienteArca ambiente)
    {
        using var c = almacen.Certificado(ambiente);
        return c is not null ? new CertificadoArcaDto(DateOnly.FromDateTime(c.NotAfter), c.GetNameInfo(X509NameType.SimpleName, forIssuer: false))
            : almacen.EsperaCertificado(ambiente) ? new CertificadoArcaDto(null, null) : null;
    }

    public async Task<Resultado<PedidoCertificadoDto>> CrearPedidoAsync(AmbienteArca ambiente, CancellationToken ct = default)
    {
        var empresa = await EmpresaAsync(ct);
        return empresa?.Cuit is not { } cuit
            ? Resultado<PedidoCertificadoDto>.Invalido("cuit", "Primero cargá el CUIT en los datos de la empresa.")
            : Resultado<PedidoCertificadoDto>.Ok(new PedidoCertificadoDto(
                $"pedido-arca-{ambiente.ToString().ToLowerInvariant()}.csr", almacen.CrearPedido(ambiente, cuit, empresa.RazonSocial ?? empresa.Nombre)));
    }

    public async Task<Resultado<EstadoArcaDto>> CargarCertificadoAsync(AmbienteArca ambiente, CargarCertificadoDto datos, CancellationToken ct = default)
    {
        const int maximo = 64 * 1024;
        if (datos.Certificado is not { Length: > 0 and <= maximo } || datos.Clave?.Length > maximo)
        {
            return Resultado<EstadoArcaDto>.Invalido("certificado", "Elegí el archivo del certificado.");
        }

        return almacen.Guardar(ambiente, datos.Certificado, datos.Clave, datos.Contrasena, await CuitAsync(ct), reloj.GetUtcNow()) is { } problema
            ? Resultado<EstadoArcaDto>.Invalido("certificado", problema)
            : Resultado<EstadoArcaDto>.Ok(await ObtenerAsync(ct));
    }

    public async Task<Resultado<EstadoArcaDto>> BorrarCertificadoAsync(AmbienteArca ambiente, CancellationToken ct = default)
    {
        if (ambiente == AmbienteArca.Produccion && await PideCaeAsync(ct))
        {
            return Resultado<EstadoArcaDto>.Invalido("certificado", "Primero desactivá la factura electrónica.");
        }

        almacen.Borrar(ambiente);
        return Resultado<EstadoArcaDto>.Ok(await ObtenerAsync(ct));
    }

    /// <summary>Entra a ARCA y compara la numeración. No emite nada.</summary>
    public Task<Resultado<PruebaArcaDto>> ProbarAsync(AmbienteArca ambiente, CancellationToken ct = default) => ConArcaAsync(async cuit =>
    {
        if (!await cliente.FuncionaAsync(ambiente, ct))
        {
            throw new ArcaSinConexionException("ARCA avisa que su servicio de facturación no está funcionando.");
        }

        var punto = await contexto.PuntoVentaAsync(ventas, Circuito.Blanco, ct);
        var filas = new List<NumeracionArcaDto>();
        foreach (var (tipo, letra) in Series)
        {
            var arca = await cliente.UltimoAsync(ambiente, cuit, punto, CodigosArca.Tipo(tipo, letra), ct);
            var aca = await contexto.Numeradores.AsNoTracking()
                .Where(n => n.Circuito == Circuito.Blanco && n.Tipo == tipo.ToString() && n.Letra == letra && n.PuntoVenta == punto)
                .Select(n => (long?)n.Ultimo).FirstOrDefaultAsync(ct) ?? await contexto.UltimoEmitidoAsync(Circuito.Blanco, tipo.ToString(), letra, punto, ct);
            filas.Add(new NumeracionArcaDto(tipo.ToString(), letra, $"{tipo.Nombre(Circuito.Blanco)} {letra}", arca, aca + 1, aca == arca));
        }

        return new PruebaArcaDto("La conexión anda: ARCA aceptó el certificado.", filas);
    });

    /// <summary>Pide el CAE de una factura B de $ 121 a consumidor final en el ARCA de pruebas. No se graba y no vale.</summary>
    public Task<Resultado<PruebaArcaDto>> FacturaDePruebaAsync(CancellationToken ct = default) => ConArcaAsync(async cuit =>
    {
        const AmbienteArca prueba = AmbienteArca.Homologacion;
        const int facturaB = 6;
        const int consumidorFinal = 5;
        const int sinIdentificar = 99;
        var punto = await contexto.PuntoVentaAsync(ventas, Circuito.Blanco, ct);
        var numero = await cliente.UltimoAsync(prueba, cuit, punto, facturaB, ct) + 1;
        var hoy = DateOnly.FromDateTime(reloj.GetLocalNow().DateTime);
        var r = await cliente.SolicitarAsync(prueba, cuit, new PedidoCae(facturaB, punto, numero, hoy, sinIdentificar, 0, consumidorFinal,
            121, 100, 0, 21, 0, Alicuotas(100, 21, 0), null, null), ct);
        return new PruebaArcaDto($"El ARCA de pruebas autorizó una factura de $ 121 con el CAE {r.Cae}. No es real y no quedó grabada.", []);
    });

    public async Task<Resultado<EstadoArcaDto>> ActivarAsync(bool pide, CancellationToken ct = default)
    {
        if (pide)
        {
            var prueba = await ProbarAsync(AmbienteArca.Produccion, ct);
            if (!prueba.Correcto)
            {
                return Resultado<EstadoArcaDto>.Invalido("arca", prueba.Errores.SelectMany(e => e.Value).ToArray());
            }

            if (prueba.Valor!.Numeraciones.FirstOrDefault(n => !n.Coincide) is { } distinta)
            {
                return Resultado<EstadoArcaDto>.Invalido("numeracion",
                    $"La numeración no coincide: {distinta.Nombre}, ARCA va por el {distinta.UltimoArca} y acá sigue el {distinta.Proximo}. Tocá \"Seguir la numeración de ARCA\".");
            }
        }
        else if (await contexto.Comprobantes.AnyAsync(c => c.CaePendiente, ct))
        {
            return Resultado<EstadoArcaDto>.Invalido("arca", "Hay comprobantes que esperan el CAE: primero tienen que autorizarse.");
        }

        var config = await contexto.ConfiguracionesArca.OrderBy(c => c.CreadoEn).FirstOrDefaultAsync(ct);
        if (config is null)
        {
            contexto.ConfiguracionesArca.Add(config = new ConfiguracionArca());
        }

        config.PideCae = pide;
        await contexto.SaveChangesAsync(ct);
        return Resultado<EstadoArcaDto>.Ok(await ObtenerAsync(ct));
    }

    /// <summary>Pone como próximo número de cada comprobante el que sigue al último de ARCA.</summary>
    public async Task<Resultado<PruebaArcaDto>> SeguirNumeracionAsync(CancellationToken ct = default)
    {
        var prueba = await ProbarAsync(AmbienteArca.Produccion, ct);
        if (!prueba.Correcto)
        {
            return prueba;
        }

        var punto = await contexto.PuntoVentaAsync(ventas, Circuito.Blanco, ct);
        var guardado = await puntos.GuardarAsync(Circuito.Blanco,
            new GuardarPuntoVentaDto(punto, prueba.Valor!.Numeraciones.Select(n => new ProximoNumeroDto(n.Tipo, n.Letra, n.UltimoArca + 1)).ToList()), ct);
        return guardado.Correcto
            ? Resultado<PruebaArcaDto>.Ok(new PruebaArcaDto("La numeración quedó igual a la de ARCA.",
                prueba.Valor.Numeraciones.Select(n => n with { Proximo = n.UltimoArca + 1, Coincide = true }).ToList()))
            : Resultado<PruebaArcaDto>.Invalido("numeracion", guardado.Errores.SelectMany(e => e.Value).ToArray());
    }

    private async Task<Resultado<PruebaArcaDto>> ConArcaAsync(Func<string, Task<PruebaArcaDto>> accion)
    {
        if (await CuitAsync(CancellationToken.None) is not { } cuit)
        {
            return Resultado<PruebaArcaDto>.Invalido("cuit", "Primero cargá el CUIT en los datos de la empresa.");
        }

        try
        {
            return Resultado<PruebaArcaDto>.Ok(await accion(cuit));
        }
        catch (Exception e) when (e is ArcaRechazoException or ArcaSinConexionException)
        {
            return Resultado<PruebaArcaDto>.Invalido("arca", e.Message);
        }
    }

    private Task<Empresa?> EmpresaAsync(CancellationToken ct) => contexto.Empresas.AsNoTracking().OrderBy(e => e.CreadoEn).FirstOrDefaultAsync(ct);

    private async Task<string?> CuitAsync(CancellationToken ct) => (await EmpresaAsync(ct))?.Cuit;

    private static string? Cortar(string? texto) => texto is { Length: > 1000 } ? texto[..1000] : texto;
}

/// <summary>Si ARCA acaba de fallar, por un rato no se lo espera en cada factura: van directo a pendientes.</summary>
public sealed class EstadoConexionArca
{
    private static readonly TimeSpan Pausa = TimeSpan.FromMinutes(1);

    private long hasta;

    public bool Caida(DateTimeOffset ahora) => ahora.UtcTicks < Interlocked.Read(ref hasta);

    internal void Fallo(DateTimeOffset ahora) => Interlocked.Exchange(ref hasta, (ahora + Pausa).UtcTicks);

    internal void Anduvo() => Interlocked.Exchange(ref hasta, 0);
}
