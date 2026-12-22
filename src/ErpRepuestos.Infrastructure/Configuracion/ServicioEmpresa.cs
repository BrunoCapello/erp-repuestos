using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Domain.Clientes;
using ErpRepuestos.Domain.Configuracion;
using ErpRepuestos.Infrastructure.Clientes;
using ErpRepuestos.Infrastructure.Compras;
using ErpRepuestos.Infrastructure.Comun;
using ErpRepuestos.Infrastructure.Persistencia;
using ErpRepuestos.Infrastructure.Tesoreria;
using ErpRepuestos.Infrastructure.Ventas;
using Microsoft.EntityFrameworkCore;

namespace ErpRepuestos.Infrastructure.Configuracion;

/// <summary>Los datos de la empresa y lo que hace falta para imprimir cada comprobante.</summary>
public sealed class ServicioEmpresa(
    ErpDbContext contexto, ServicioVentas ventas, ConsultasCompras compras, ServicioCuentaCorriente cobros, ServicioPagos pagos)
{
    /// <summary>Si todavía no se cargó, vacía.</summary>
    public async Task<EmpresaDto> ObtenerAsync(CancellationToken ct = default) =>
        await contexto.Empresas.AsNoTracking().OrderBy(e => e.CreadoEn).FirstOrDefaultAsync(ct) is { } e ? ADto(e) : new EmpresaDto("");

    public async Task<Resultado<EmpresaDto>> GuardarAsync(EmpresaDto datos, CancellationToken ct = default)
    {
        var nombre = Limpio(datos.Nombre);
        if (nombre is null)
        {
            return Resultado<EmpresaDto>.Invalido("nombre", "Falta el nombre de la empresa.");
        }

        if (!Enum.TryParse<CondicionIva>(datos.CondicionIva, out var condicion) || condicion == CondicionIva.ConsumidorFinal)
        {
            return Resultado<EmpresaDto>.Invalido("condicionIva", "Elegí la condición frente al IVA.");
        }

        var cuit = Limpio(datos.Cuit);
        if (cuit is not null)
        {
            cuit = new string(cuit.Where(char.IsDigit).ToArray());
            if (!ServicioClientes.CuitValido(cuit))
            {
                return Resultado<EmpresaDto>.Invalido("cuit", "El CUIT no es válido: revisá los números.");
            }
        }

        var logo = datos.Logo is { Length: > 0 } ? datos.Logo : null;
        if (logo is not null && (logo.Length > Empresa.TamanoMaximoLogo || !EsImagen(logo)))
        {
            return Resultado<EmpresaDto>.Invalido("logo", "El logo tiene que ser una imagen PNG o JPG de hasta 512 KB.");
        }

        var largos = new (string? Texto, int Maximo, string Campo)[]
        {
            (nombre, 100, "nombre"), (datos.RazonSocial, 100, "razón social"), (datos.IngresosBrutos, 30, "ingresos brutos"), (datos.Direccion, 150, "dirección"),
            (datos.Localidad, 100, "localidad"), (datos.Provincia, 100, "provincia"), (datos.CodigoPostal, 10, "código postal"),
            (datos.Telefono, 50, "teléfono"), (datos.Email, 150, "email"), (datos.PrefijoCodigo, 10, "prefijo"), (datos.Pie, 500, "pie"),
        };
        if (largos.FirstOrDefault(l => (l.Texto?.Trim().Length ?? 0) > l.Maximo) is { Campo: not null } largo)
        {
            return Resultado<EmpresaDto>.Invalido(largo.Campo, $"El texto de {largo.Campo} es muy largo (máximo {largo.Maximo}).");
        }

        // Una sola: si dos guardan a la vez por primera vez, la segunda espera y edita la de la primera.
        await using var transaccion = await contexto.Database.BeginTransactionAsync(ct);
        await contexto.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtext('empresa'))", ct);
        var empresa = await contexto.Empresas.OrderBy(e => e.CreadoEn).FirstOrDefaultAsync(ct);
        if (empresa is null)
        {
            empresa = new Empresa();
            contexto.Empresas.Add(empresa);
        }

        empresa.Nombre = nombre;
        empresa.RazonSocial = Limpio(datos.RazonSocial);
        empresa.Cuit = cuit;
        empresa.CondicionIva = condicion;
        empresa.IngresosBrutos = Limpio(datos.IngresosBrutos);
        empresa.InicioActividades = datos.InicioActividades;
        empresa.Direccion = Limpio(datos.Direccion);
        empresa.Localidad = Limpio(datos.Localidad);
        empresa.Provincia = Limpio(datos.Provincia);
        empresa.CodigoPostal = Limpio(datos.CodigoPostal);
        empresa.Telefono = Limpio(datos.Telefono);
        empresa.Email = Limpio(datos.Email);
        empresa.PrefijoCodigo = Limpio(datos.PrefijoCodigo);
        empresa.Pie = Limpio(datos.Pie);
        empresa.Logo = logo;
        await contexto.SaveChangesAsync(ct);
        await transaccion.CommitAsync(ct);
        return Resultado<EmpresaDto>.Ok(ADto(empresa));
    }

    /// <summary>null si no existe o es de un modo que no se está viendo.</summary>
    public async Task<ParaImprimirDto?> VentaAsync(Guid id, CancellationToken ct = default)
    {
        if (await ventas.ObtenerAsync(id, ct) is not { } venta)
        {
            return null;
        }

        var datos = await contexto.Comprobantes.AsNoTracking().Where(c => c.Id == id).Select(c => new { c.Direccion, c.DepositoId }).FirstAsync(ct);
        var titular = await ClienteAsync(venta.ClienteId, ct);

        // En papel va el nombre, no el usuario con el que entra.
        venta = venta with { Vendedor = await NombreAsync(venta.Vendedor, ct) };

        // Lo que se copió al comprobante manda sobre la ficha: así una reimpresión sale igual.
        titular = titular with
        {
            RazonSocial = venta.RazonSocial, Cuit = venta.Cuit, CondicionIva = venta.CondicionIva, Direccion = datos.Direccion ?? titular.Direccion,
        };
        return new ParaImprimirDto(await ObtenerAsync(ct), titular, await DepositoAsync(datos.DepositoId, ct),
            await UbicacionesAsync(venta.Items.Select(i => i.ArticuloId), ct), Venta: venta);
    }

    public async Task<ParaImprimirDto?> CompraAsync(Guid id, CancellationToken ct = default)
    {
        if (await compras.ObtenerAsync(id, ct) is not { } compra)
        {
            return null;
        }

        return new ParaImprimirDto(await ObtenerAsync(ct), await ProveedorAsync(compra.ProveedorId, ct) with { RazonSocial = compra.RazonSocial, Cuit = compra.Cuit },
            await DepositoAsync(compra.DepositoId, ct), await UbicacionesAsync(compra.Items.Select(i => i.ArticuloId), ct),
            Compra: compra with { Usuario = await NombreAsync(compra.Usuario, ct) });
    }

    public async Task<ParaImprimirDto?> ReciboAsync(Guid id, CancellationToken ct = default) =>
        await cobros.ObtenerReciboAsync(id, ct) is { } recibo
            ? new ParaImprimirDto(await ObtenerAsync(ct), await ClienteAsync(recibo.TitularId, ct), null, new Dictionary<Guid, string>(), Recibo: recibo with { Usuario = await NombreAsync(recibo.Usuario, ct) })
            : null;

    public async Task<ParaImprimirDto?> PagoAsync(Guid id, CancellationToken ct = default) =>
        await pagos.ObtenerPagoAsync(id, ct) is { } pago
            ? new ParaImprimirDto(await ObtenerAsync(ct), await ProveedorAsync(pago.TitularId, ct), null, new Dictionary<Guid, string>(), Recibo: pago with { Usuario = await NombreAsync(pago.Usuario, ct) }, EsPago: true)
            : null;

    private async Task<string> NombreAsync(string usuario, CancellationToken ct) =>
        await contexto.Users.AsNoTracking().Where(u => u.UserName == usuario).Select(u => u.NombreCompleto).FirstOrDefaultAsync(ct) ?? usuario;

    private Task<DatosTitularDto> ClienteAsync(Guid id, CancellationToken ct) =>
        contexto.Clientes.AsNoTracking().Where(c => c.Id == id)
            .Select(c => new DatosTitularDto(c.Codigo, c.RazonSocial, c.Cuit, c.CondicionIva.ToString(), c.Direccion, c.Localidad, c.Provincia, c.CodigoPostal, c.Telefono))
            .FirstAsync(ct);

    private Task<DatosTitularDto> ProveedorAsync(Guid id, CancellationToken ct) =>
        contexto.Proveedores.AsNoTracking().Where(p => p.Id == id)
            .Select(p => new DatosTitularDto(p.Codigo, p.RazonSocial, p.Cuit, p.CondicionIva.ToString(), p.Direccion, p.Localidad, p.Provincia, p.CodigoPostal, p.Telefono))
            .FirstAsync(ct);

    private Task<string?> DepositoAsync(Guid id, CancellationToken ct) =>
        contexto.Depositos.AsNoTracking().Where(d => d.Id == id).Select(d => (string?)d.Nombre).FirstOrDefaultAsync(ct);

    private async Task<IReadOnlyDictionary<Guid, string>> UbicacionesAsync(IEnumerable<Guid?> articulos, CancellationToken ct)
    {
        var ids = articulos.OfType<Guid>().Distinct().ToList();
        return await contexto.Articulos.AsNoTracking().Where(a => ids.Contains(a.Id) && a.Ubicacion != null)
            .ToDictionaryAsync(a => a.Id, a => a.Ubicacion!, ct);
    }

    private static bool EsImagen(byte[] datos) =>
        datos.AsSpan().StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47]) || datos.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]);

    private static string? Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    private static EmpresaDto ADto(Empresa e) => new(e.Nombre, e.RazonSocial, e.Cuit, e.CondicionIva.ToString(), e.IngresosBrutos, e.InicioActividades,
        e.Direccion, e.Localidad, e.Provincia, e.CodigoPostal, e.Telefono, e.Email, e.PrefijoCodigo, e.Pie, e.Logo);
}
