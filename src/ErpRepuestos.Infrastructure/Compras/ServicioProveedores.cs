using System.Globalization;
using ErpRepuestos.Contratos.Compras;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Domain.Clientes;
using ErpRepuestos.Domain.Compras;
using ErpRepuestos.Domain.Comun;
using ErpRepuestos.Infrastructure.Clientes;
using ErpRepuestos.Infrastructure.Comun;
using ErpRepuestos.Infrastructure.Persistencia;
using ErpRepuestos.Infrastructure.Tesoreria;
using ErpRepuestos.Infrastructure.Ventas;
using Microsoft.EntityFrameworkCore;

namespace ErpRepuestos.Infrastructure.Compras;

/// <summary>Alta, modificación, baja lógica y búsqueda de proveedores.</summary>
public sealed class ServicioProveedores(ErpDbContext contexto)
{
    public const int TamanoPaginaMaximo = 200;

    public async Task<PaginaDto<ProveedorResumenDto>> BuscarAsync(FiltroProveedoresDto filtro, CancellationToken ct = default)
    {
        var pagina = Math.Max(filtro.Pagina ?? 1, 1);
        var tamano = Math.Clamp(filtro.Tamano ?? 50, 1, TamanoPaginaMaximo);
        var consulta = contexto.Proveedores.AsNoTracking();
        if (filtro.Inactivos != true)
        {
            consulta = consulta.Where(p => p.Activo);
        }

        var limpio = filtro.Texto?.Trim() ?? "";
        foreach (var palabra in limpio.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var patron = Busqueda.Contiene(palabra);
            var numeros = new string(palabra.Where(char.IsDigit).ToArray());
            long? comoNumero = CodigoVisible.Valido(palabra) ? CodigoVisible.Numero(palabra) : null;
            consulta = consulta.Where(p =>
                p.CodigoNumero == comoNumero
                || EF.Functions.ILike(p.RazonSocial, patron, "\\")
                || (p.NombreFantasia != null && EF.Functions.ILike(p.NombreFantasia, patron, "\\"))
                || (numeros.Length >= 4 && p.Cuit != null && p.Cuit.Contains(numeros)));
        }

        var total = await consulta.CountAsync(ct);
        var items = await consulta
            .OrderBy(p => p.Codigo == limpio ? 0 : 1).ThenBy(p => p.RazonSocial).ThenBy(p => p.Codigo)
            .Skip((pagina - 1) * tamano)
            .Take(tamano)
            .Select(p => new ProveedorResumenDto(p.Id, p.Codigo, p.RazonSocial, p.Cuit, p.CondicionIva.ToString(), p.Localidad, p.Telefono, p.Bonificacion, p.Activo))
            .ToListAsync(ct);
        return new PaginaDto<ProveedorResumenDto>(items, total, pagina, tamano);
    }

    public async Task<ProveedorDto?> ObtenerAsync(Guid id, CancellationToken ct = default) =>
        await contexto.Proveedores.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct) is { } p ? ADto(p) : null;

    /// <summary>Por el código tal cual, o por su valor si hay uno solo ("12" encuentra al "00012").</summary>
    public async Task<ProveedorDto?> ObtenerPorCodigoAsync(string codigo, CancellationToken ct = default)
    {
        codigo = codigo.Trim();
        var proveedor = await contexto.Proveedores.AsNoTracking().FirstOrDefaultAsync(p => p.Codigo == codigo, ct);
        if (proveedor is null && CodigoVisible.Valido(codigo))
        {
            var numero = CodigoVisible.Numero(codigo);
            var mismos = await contexto.Proveedores.AsNoTracking().Where(p => p.CodigoNumero == numero).Take(2).ToListAsync(ct);
            proveedor = mismos.Count == 1 ? mismos[0] : null;
        }

        return proveedor is null ? null : ADto(proveedor);
    }

    public async Task<Resultado<ProveedorDto>> CrearAsync(GuardarProveedorDto datos, CancellationToken ct = default)
    {
        if (await ValidarAsync(datos, null, ct) is { } error)
        {
            return error;
        }

        await using var transaccion = await contexto.Database.BeginTransactionAsync(ct);

        // De a un alta por vez: dos a la vez no toman el mismo número.
        await contexto.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(hashtext('proveedor'))", ct);
        var codigo = LectorPagos.Texto(datos.Codigo, 50);
        if (codigo is not null && !CodigoVisible.Valido(codigo))
        {
            return Mal("codigo", $"El código tiene que ser un número mayor a cero, de hasta {CodigoVisible.LargoMaximo} dígitos.");
        }

        if (codigo is not null && await contexto.Proveedores.AnyAsync(p => p.Codigo == codigo, ct))
        {
            return Mal("codigo", $"Ya existe un proveedor con el código {codigo}.");
        }

        var proveedor = new Proveedor { RazonSocial = "" };
        Aplicar(proveedor, datos);
        proveedor.Codigo = codigo ?? ((await contexto.Proveedores.MaxAsync(p => (long?)p.CodigoNumero, ct) ?? 0) + 1).ToString(CultureInfo.InvariantCulture);
        contexto.Proveedores.Add(proveedor);
        await contexto.SaveChangesAsync(ct);
        await transaccion.CommitAsync(ct);
        return Resultado<ProveedorDto>.Ok(ADto(proveedor));
    }

    public async Task<Resultado<ProveedorDto>> EditarAsync(Guid id, GuardarProveedorDto datos, CancellationToken ct = default)
    {
        var proveedor = await contexto.Proveedores.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (proveedor is null)
        {
            return Resultado<ProveedorDto>.NoEncontrado();
        }

        if (await ValidarAsync(datos, id, ct) is { } error)
        {
            return error;
        }

        if (!string.IsNullOrWhiteSpace(datos.Codigo) && datos.Codigo.Trim() != proveedor.Codigo)
        {
            return Mal("codigo", "El código de un proveedor no se cambia.");
        }

        Aplicar(proveedor, datos);
        await contexto.SaveChangesAsync(ct);
        return Resultado<ProveedorDto>.Ok(ADto(proveedor));
    }

    public async Task<Resultado<ProveedorDto>> CambiarActivoAsync(Guid id, bool activo, CancellationToken ct = default)
    {
        var proveedor = await contexto.Proveedores.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (proveedor is null)
        {
            return Resultado<ProveedorDto>.NoEncontrado();
        }

        if (activo)
        {
            proveedor.Reactivar();
        }
        else
        {
            proveedor.DarDeBaja();
        }

        await contexto.SaveChangesAsync(ct);
        return Resultado<ProveedorDto>.Ok(ADto(proveedor));
    }

    private async Task<Resultado<ProveedorDto>?> ValidarAsync(GuardarProveedorDto d, Guid? id, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(d.RazonSocial) || d.RazonSocial.Trim().Length > 200)
        {
            return Mal("razonSocial", "La razón social es obligatoria (hasta 200 caracteres).");
        }

        if (!Enum.GetNames<CondicionIva>().Contains(d.CondicionIva))
        {
            return Mal("condicionIva", "Elegí la condición frente al IVA.");
        }

        var cuit = ServicioClientes.NormalizarCuit(d.Cuit);
        if (cuit is not null && !ServicioClientes.CuitValido(cuit))
        {
            return Mal("cuit", "El CUIT no es válido: tienen que ser 11 números y el último es el verificador.");
        }

        if (cuit is null && d.CondicionIva != nameof(CondicionIva.ConsumidorFinal))
        {
            return Mal("cuit", "Para esa condición de IVA hace falta el CUIT.");
        }

        // Cargar dos veces al mismo proveedor parte su cuenta en dos.
        if (cuit is not null && await contexto.Proveedores.AsNoTracking().Where(p => p.Cuit == cuit && p.Id != id && p.Activo).Select(p => p.Codigo + " " + p.RazonSocial).FirstOrDefaultAsync(ct) is { } otro
            && (id is null || !await contexto.Proveedores.AnyAsync(p => p.Id == id && p.Cuit == cuit, ct)))
        {
            return Mal("cuit", $"Ya hay un proveedor con ese CUIT: {otro}.");
        }

        if (d.Bonificacion is < 0 or > 100)
        {
            return Mal("bonificacion", "La bonificación va de 0 a 100 %.");
        }

        if (d.DiasVencimiento is < 0 or > 720)
        {
            return Mal("diasVencimiento", "Los días para pagar van de 0 a 720.");
        }

        if (d.LimiteCredito < 0)
        {
            return Mal("limiteCredito", "El límite de crédito no puede ser negativo.");
        }

        if (!string.IsNullOrWhiteSpace(d.Email) && !d.Email.Contains('@'))
        {
            return Mal("email", "El mail no es válido.");
        }

        return null;
    }

    private static void Aplicar(Proveedor p, GuardarProveedorDto d)
    {
        p.RazonSocial = d.RazonSocial.Trim();
        p.NombreFantasia = LectorPagos.Texto(d.NombreFantasia, 200);
        p.Cuit = ServicioClientes.NormalizarCuit(d.Cuit);
        p.CondicionIva = Enum.Parse<CondicionIva>(d.CondicionIva);
        p.IngresosBrutos = LectorPagos.Texto(d.IngresosBrutos, 50);
        p.Direccion = LectorPagos.Texto(d.Direccion, 200);
        p.Localidad = LectorPagos.Texto(d.Localidad, 100);
        p.Provincia = LectorPagos.Texto(d.Provincia, 100);
        p.CodigoPostal = LectorPagos.Texto(d.CodigoPostal, 20);
        p.Telefono = LectorPagos.Texto(d.Telefono, 100);
        p.Fax = LectorPagos.Texto(d.Fax, 100);
        p.Contacto = LectorPagos.Texto(d.Contacto, 100);
        p.Email = LectorPagos.Texto(d.Email, 200);
        p.PaginaWeb = LectorPagos.Texto(d.PaginaWeb, 200);
        p.CuentaCorriente = d.CuentaCorriente;
        p.DiasVencimiento = d.DiasVencimiento;
        p.LimiteCredito = d.LimiteCredito is { } l ? Math.Round(l, 2) : null;
        p.Bonificacion = Math.Round(d.Bonificacion, 4);
        p.ClaseComprobante = LectorPagos.Texto(d.ClaseComprobante, 100);
        p.Transporte = LectorPagos.Texto(d.Transporte, 100);
        p.Cbu = LectorPagos.Texto(d.Cbu, 50);
        p.Observaciones = LectorPagos.Texto(d.Observaciones, 2000);
    }

    private static ProveedorDto ADto(Proveedor p) => new(p.Id, p.Codigo, p.Activo, p.CreadoEn, new GuardarProveedorDto(
        p.Codigo, p.RazonSocial, p.NombreFantasia, p.Cuit, p.CondicionIva.ToString(), p.IngresosBrutos, p.Direccion, p.Localidad, p.Provincia, p.CodigoPostal,
        p.Telefono, p.Fax, p.Contacto, p.Email, p.PaginaWeb, p.CuentaCorriente, p.DiasVencimiento, p.LimiteCredito, p.Bonificacion, p.ClaseComprobante,
        p.Transporte, p.Cbu, p.Observaciones));

    private static Resultado<ProveedorDto> Mal(string campo, string mensaje) => Resultado<ProveedorDto>.Invalido(campo, mensaje);
}
