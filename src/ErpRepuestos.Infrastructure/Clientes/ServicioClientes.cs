using ErpRepuestos.Domain.Comun;
using System.Globalization;
using ErpRepuestos.Contratos.Clientes;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Domain.Clientes;
using ErpRepuestos.Infrastructure.Comun;
using ErpRepuestos.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ErpRepuestos.Infrastructure.Clientes;

/// <summary>Alta, modificación, baja lógica y búsqueda de clientes.</summary>
public sealed class ServicioClientes(ErpDbContext contexto)
{
    public const int TamanoPaginaMaximo = 200;

    public async Task<PaginaDto<ClienteResumenDto>> BuscarAsync(FiltroClientesDto filtro, CancellationToken ct = default)
    {
        var pagina = Math.Max(filtro.Pagina ?? 1, 1);
        var tamano = Math.Clamp(filtro.Tamano ?? 50, 1, TamanoPaginaMaximo);
        var consulta = contexto.Clientes.AsNoTracking();
        if (filtro.Inactivos != true)
        {
            consulta = consulta.Where(c => c.Activo);
        }

        if (filtro.CodigoDesde is { } cd)
        {
            consulta = consulta.Where(c => c.CodigoNumero >= cd);
        }

        if (filtro.CodigoHasta is { } ch)
        {
            consulta = consulta.Where(c => c.CodigoNumero <= ch);
        }

        if (Enum.TryParse<CondicionIva>(filtro.CondicionIva, out var condicion))
        {
            consulta = consulta.Where(c => c.CondicionIva == condicion);
        }

        if (Enum.TryParse<ListaPrecio>(filtro.Lista, out var lista))
        {
            consulta = consulta.Where(c => c.Lista == lista);
        }

        var limpio = filtro.Texto?.Trim() ?? "";
        var codigoExacto = limpio;
        foreach (var palabra in limpio.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var patron = $"%{EscaparLike(palabra)}%";
            var soloNumeros = new string(palabra.Where(char.IsDigit).ToArray());
            long? comoNumero = CodigoVisible.Valido(palabra) ? CodigoVisible.Numero(palabra) : null;
            consulta = consulta.Where(x =>
                x.Codigo == palabra
                || x.CodigoNumero == comoNumero
                || EF.Functions.ILike(x.RazonSocial, patron)
                || (x.NombreFantasia != null && EF.Functions.ILike(x.NombreFantasia, patron))
                || (soloNumeros.Length >= 4 && x.Cuit != null && x.Cuit.Contains(soloNumeros)));
        }

        var total = await consulta.CountAsync(ct);
        var items = await consulta
            .OrderBy(x => x.Codigo == codigoExacto ? 0 : 1)
            .ThenBy(x => x.RazonSocial)
            .ThenBy(x => x.Codigo)
            .Skip((pagina - 1) * tamano)
            .Take(tamano)
            .Select(x => new ClienteResumenDto(x.Id, x.Codigo, x.RazonSocial, x.Cuit, x.CondicionIva.ToString(), x.Localidad, x.Telefono,
                x.Lista.ToString(), x.Descuento, x.Recargo, x.Activo))
            .ToListAsync(ct);
        return new PaginaDto<ClienteResumenDto>(items, total, pagina, tamano);
    }

    public async Task<ClienteDto?> ObtenerAsync(Guid id, CancellationToken ct = default) =>
        await contexto.Clientes.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct) is { } c ? ADto(c) : null;

    /// <summary>
    /// Busca por el código tal cual se escribió. Si no hay ninguno así y un solo cliente vale lo mismo como número
    /// ("944" y el código es "0944"), devuelve ese.
    /// </summary>
    public async Task<ClienteDto?> ObtenerPorCodigoAsync(string codigo, CancellationToken ct = default)
    {
        codigo = codigo.Trim();
        var cliente = await contexto.Clientes.AsNoTracking().FirstOrDefaultAsync(c => c.Codigo == codigo, ct);
        if (cliente is null && CodigoVisible.Valido(codigo))
        {
            var numero = CodigoVisible.Numero(codigo);
            var mismos = await contexto.Clientes.AsNoTracking().Where(c => c.CodigoNumero == numero).Take(2).ToListAsync(ct);
            cliente = mismos.Count == 1 ? mismos[0] : null;
        }

        return cliente is null ? null : ADto(cliente);
    }

    public async Task<Resultado<ClienteDto>> CrearAsync(GuardarClienteDto datos)
    {
        if ((Validar(datos) ?? await ValidarVendedorAsync(datos)) is { } error)
        {
            return error;
        }

        var pedido = string.IsNullOrWhiteSpace(datos.Codigo) ? null : datos.Codigo.Trim();
        if (pedido is not null)
        {
            if (!CodigoVisible.Valido(pedido))
            {
                return Resultado<ClienteDto>.Invalido("codigo",
                    $"El código tiene que ser un número mayor a cero, de hasta {CodigoVisible.LargoMaximo} dígitos.");
            }

            if (await contexto.Clientes.AnyAsync(c => c.Codigo == pedido))
            {
                return Resultado<ClienteDto>.Invalido("codigo", $"Ya existe un cliente con el código {pedido}.");
            }
        }

        // Si dos usuarios crean a la vez, uno choca con el índice único y se reintenta con el número siguiente.
        for (var intento = 0; ; intento++)
        {
            var cliente = new Cliente { RazonSocial = "" };
            Aplicar(cliente, datos);
            cliente.Codigo = pedido ?? ((await contexto.Clientes.MaxAsync(c => (long?)c.CodigoNumero) ?? 0) + 1).ToString(CultureInfo.InvariantCulture);
            contexto.Clientes.Add(cliente);
            try
            {
                await contexto.SaveChangesAsync();
                return Resultado<ClienteDto>.Ok(ADto(cliente));
            }
            catch (DbUpdateException e) when (pedido is null && intento < 3
                && e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                foreach (var pendiente in contexto.ChangeTracker.Entries().Where(x => x.State == EntityState.Added).ToList())
                {
                    pendiente.State = EntityState.Detached;
                }
            }
        }
    }

    public async Task<Resultado<ClienteDto>> EditarAsync(Guid id, GuardarClienteDto datos)
    {
        var cliente = await contexto.Clientes.FirstOrDefaultAsync(c => c.Id == id);
        if (cliente is null)
        {
            return Resultado<ClienteDto>.NoEncontrado();
        }

        if ((Validar(datos) ?? await ValidarVendedorAsync(datos)) is { } error)
        {
            return error;
        }

        if (!string.IsNullOrWhiteSpace(datos.Codigo) && datos.Codigo.Trim() != cliente.Codigo)
        {
            return Resultado<ClienteDto>.Invalido("codigo", "El código de un cliente no se cambia.");
        }

        Aplicar(cliente, datos);
        await contexto.SaveChangesAsync();
        return Resultado<ClienteDto>.Ok(ADto(cliente));
    }

    public async Task<Resultado<ClienteDto>> CambiarActivoAsync(Guid id, bool activo)
    {
        var cliente = await contexto.Clientes.FirstOrDefaultAsync(c => c.Id == id);
        if (cliente is null)
        {
            return Resultado<ClienteDto>.NoEncontrado();
        }

        if (activo)
        {
            cliente.Reactivar();
        }
        else
        {
            cliente.DarDeBaja();
        }

        await contexto.SaveChangesAsync();
        return Resultado<ClienteDto>.Ok(ADto(cliente));
    }

    /// <summary>Deja solo los números del CUIT. Devuelve null si no hay nada escrito.</summary>
    public static string? NormalizarCuit(string? cuit)
    {
        var numeros = new string((cuit ?? "").Where(char.IsDigit).ToArray());
        return numeros.Length == 0 ? null : numeros;
    }

    /// <summary>CUIT de 11 números con el dígito verificador correcto (módulo 11).</summary>
    public static bool CuitValido(string cuit)
    {
        if (cuit.Length != 11 || !cuit.All(char.IsDigit))
        {
            return false;
        }

        int[] pesos = [5, 4, 3, 2, 7, 6, 5, 4, 3, 2];
        var suma = pesos.Select((p, i) => p * (cuit[i] - '0')).Sum();
        var verificador = 11 - suma % 11;
        verificador = verificador switch { 11 => 0, 10 => 9, _ => verificador };
        return verificador == cuit[10] - '0';
    }

    private static Resultado<ClienteDto>? Validar(GuardarClienteDto d)
    {
        if (string.IsNullOrWhiteSpace(d.RazonSocial) || d.RazonSocial.Trim().Length > 200)
        {
            return Resultado<ClienteDto>.Invalido("razonSocial", "La razón social es obligatoria (hasta 200 caracteres).");
        }

        if (!Enum.GetNames<CondicionIva>().Contains(d.CondicionIva))
        {
            return Resultado<ClienteDto>.Invalido("condicionIva", "Elegí la condición frente al IVA.");
        }

        if (!Enum.GetNames<ListaPrecio>().Contains(d.Lista))
        {
            return Resultado<ClienteDto>.Invalido("lista", "La lista tiene que ser Publico, Mayorista o Mecanicos.");
        }

        var cuit = NormalizarCuit(d.Cuit);
        if (cuit is not null && !CuitValido(cuit))
        {
            return Resultado<ClienteDto>.Invalido("cuit", "El CUIT no es válido: tienen que ser 11 números y el último es el verificador.");
        }

        if (cuit is null && d.CondicionIva is nameof(CondicionIva.ResponsableInscripto) or nameof(CondicionIva.Monotributo) or nameof(CondicionIva.Exento))
        {
            return Resultado<ClienteDto>.Invalido("cuit", "Para esa condición de IVA hace falta el CUIT.");
        }

        if (d.Descuento is < 0 or > 100 || d.Recargo is < 0 or > 1000)
        {
            return Resultado<ClienteDto>.Invalido("descuento", "El descuento va de 0 a 100 % y el recargo no puede ser negativo.");
        }

        if (d.LimiteCredito < 0)
        {
            return Resultado<ClienteDto>.Invalido("limiteCredito", "El límite de crédito no puede ser negativo.");
        }

        if (!string.IsNullOrWhiteSpace(d.Email) && (!d.Email.Contains('@') || d.Email.Trim().Length > 200))
        {
            return Resultado<ClienteDto>.Invalido("email", "El mail no es válido.");
        }

        return null;
    }

    private async Task<Resultado<ClienteDto>?> ValidarVendedorAsync(GuardarClienteDto d)
    {
        if (string.IsNullOrWhiteSpace(d.Vendedor))
        {
            return null;
        }

        var vendedor = d.Vendedor.Trim().ToLowerInvariant();
        return await contexto.Users.AnyAsync(u => u.UserName == vendedor && u.EsVendedor)
            ? null
            : Resultado<ClienteDto>.Invalido("vendedor", "El vendedor no existe o no está marcado como vendedor.");
    }

    private static void Aplicar(Cliente c, GuardarClienteDto d)
    {
        c.RazonSocial = d.RazonSocial.Trim();
        c.NombreFantasia = Opcional(d.NombreFantasia, 200);
        c.Cuit = NormalizarCuit(d.Cuit);
        c.CondicionIva = Enum.Parse<CondicionIva>(d.CondicionIva);
        c.Direccion = Opcional(d.Direccion, 200);
        c.Localidad = Opcional(d.Localidad, 100);
        c.Provincia = Opcional(d.Provincia, 100);
        c.CodigoPostal = Opcional(d.CodigoPostal, 20);
        c.Telefono = Opcional(d.Telefono, 100);
        c.Email = Opcional(d.Email, 200);
        c.Lista = Enum.Parse<ListaPrecio>(d.Lista);
        c.Descuento = Math.Round(d.Descuento, 4);
        c.Recargo = Math.Round(d.Recargo, 4);
        c.CuentaCorriente = d.CuentaCorriente;
        c.LimiteCredito = d.LimiteCredito is { } l ? Math.Round(l, 2) : null;
        c.Observaciones = Opcional(d.Observaciones, 2000);
        c.Vendedor = string.IsNullOrWhiteSpace(d.Vendedor) ? null : d.Vendedor.Trim().ToLowerInvariant();
    }

    private static string? Opcional(string? texto, int largo) =>
        string.IsNullOrWhiteSpace(texto) ? null : texto.Trim() is var t && t.Length > largo ? t[..largo] : texto.Trim();

    private static ClienteDto ADto(Cliente c) => new(
        c.Id, c.Codigo, c.RazonSocial, c.NombreFantasia, c.Cuit, c.CondicionIva.ToString(), c.Direccion, c.Localidad, c.Provincia,
        c.CodigoPostal, c.Telefono, c.Email, c.Lista.ToString(), c.Descuento, c.Recargo, c.CuentaCorriente, c.LimiteCredito,
        c.Observaciones, c.Activo, c.CreadoEn, c.Vendedor);

    private static string EscaparLike(string texto) =>
        texto.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");
}
