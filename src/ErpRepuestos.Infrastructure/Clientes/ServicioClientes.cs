using ErpRepuestos.Domain.Comun;
using System.Globalization;
using ErpRepuestos.Contratos.Clientes;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Domain.Clientes;
using ErpRepuestos.Domain.Configuracion;
using ErpRepuestos.Domain.Ventas;
using ErpRepuestos.Infrastructure.Auditoria;
using ErpRepuestos.Infrastructure.Comun;
using ErpRepuestos.Infrastructure.Persistencia;
using ErpRepuestos.Infrastructure.Tesoreria;
using ErpRepuestos.Infrastructure.Ventas;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ErpRepuestos.Infrastructure.Clientes;

/// <summary>Alta, modificación, baja lógica y búsqueda de clientes.</summary>
public sealed class ServicioClientes(ErpDbContext contexto, IModoActual modoActual, IUsuarioActual usuarioActual, TimeProvider reloj)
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

        if (!string.IsNullOrWhiteSpace(filtro.Localidad))
        {
            var localidad = $"%{EscaparLike(filtro.Localidad.Trim())}%";
            consulta = consulta.Where(c => c.Localidad != null && EF.Functions.ILike(c.Localidad, localidad));
        }

        if (!string.IsNullOrWhiteSpace(filtro.Provincia))
        {
            var provincia = $"%{EscaparLike(filtro.Provincia.Trim())}%";
            consulta = consulta.Where(c => c.Provincia != null && EF.Functions.ILike(c.Provincia, provincia));
        }

        if (!string.IsNullOrWhiteSpace(filtro.Zona))
        {
            consulta = consulta.Where(c => c.Zona == filtro.Zona);
        }

        if (!string.IsNullOrWhiteSpace(filtro.Vendedor))
        {
            var vendedor = filtro.Vendedor.Trim().ToLowerInvariant();
            consulta = consulta.Where(c => c.Vendedor == vendedor);
        }

        foreach (var palabra in Palabras(filtro.RazonSocial))
        {
            consulta = consulta.Where(c => EF.Functions.ILike(c.RazonSocial, palabra));
        }

        foreach (var palabra in Palabras(filtro.NombreFantasia))
        {
            consulta = consulta.Where(c => c.NombreFantasia != null && EF.Functions.ILike(c.NombreFantasia, palabra));
        }

        if (NormalizarCuit(filtro.Cuit) is { } cuit)
        {
            consulta = consulta.Where(c => c.Cuit != null && c.Cuit.Contains(cuit));
        }

        if (NormalizarCuit(filtro.Documento) is { } documento)
        {
            consulta = consulta.Where(c => c.Documento != null && c.Documento.Replace(".", "").Contains(documento));
        }

        if (!string.IsNullOrWhiteSpace(filtro.Email))
        {
            var email = $"%{EscaparLike(filtro.Email.Trim())}%";
            consulta = consulta.Where(c => c.Email != null && EF.Functions.ILike(c.Email, email));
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
                || (soloNumeros.Length >= 4 && x.Cuit != null && x.Cuit.Contains(soloNumeros))
                || (soloNumeros.Length >= 4 && x.Documento != null && x.Documento.Contains(soloNumeros)));
        }

        var total = await consulta.CountAsync(ct);
        var items = await consulta
            .OrderBy(x => x.Codigo == codigoExacto ? 0 : 1)
            .ThenBy(x => x.RazonSocial)
            .ThenBy(x => x.Codigo)
            .Skip((pagina - 1) * tamano)
            .Take(tamano)
            .Select(x => new ClienteResumenDto(x.Id, x.Codigo, x.RazonSocial, x.Cuit, x.CondicionIva.ToString(), x.Localidad, x.Telefono,
                x.Lista.ToString(), x.Descuento, x.Recargo, x.Activo, x.Direccion, x.Zona))
            .ToListAsync(ct);
        return new PaginaDto<ClienteResumenDto>(items, total, pagina, tamano);
    }

    public async Task<ClienteDto?> ObtenerAsync(Guid id, CancellationToken ct = default) =>
        await contexto.Clientes.AsNoTracking().Include(c => c.Descuentos).FirstOrDefaultAsync(c => c.Id == id, ct) is { } c ? await ADtoAsync(c, ct) : null;

    public async Task<LugaresClientesDto> LugaresAsync(CancellationToken ct = default) => new(
        await contexto.Clientes.Where(c => c.Localidad != null).Select(c => c.Localidad!).Distinct().OrderBy(l => l).ToListAsync(ct),
        await contexto.Clientes.Where(c => c.Provincia != null).Select(c => c.Provincia!).Distinct().OrderBy(p => p).ToListAsync(ct));

    /// <summary>
    /// Busca por el código tal cual se escribió. Si no hay ninguno así y un solo cliente vale lo mismo como número
    /// ("944" y el código es "0944"), devuelve ese.
    /// </summary>
    public async Task<ClienteDto?> ObtenerPorCodigoAsync(string codigo, CancellationToken ct = default)
    {
        codigo = codigo.Trim();
        var cliente = await contexto.Clientes.AsNoTracking().Include(c => c.Descuentos).FirstOrDefaultAsync(c => c.Codigo == codigo, ct);
        if (cliente is null && CodigoVisible.Valido(codigo))
        {
            var numero = CodigoVisible.Numero(codigo);
            var mismos = await contexto.Clientes.AsNoTracking().Include(c => c.Descuentos).Where(c => c.CodigoNumero == numero).Take(2).ToListAsync(ct);
            cliente = mismos.Count == 1 ? mismos[0] : null;
        }

        return cliente is null ? null : await ADtoAsync(cliente, ct);
    }

    public async Task<Resultado<ClienteDto>> CrearAsync(GuardarClienteDto datos)
    {
        if ((Validar(datos) ?? await ValidarVendedorAsync(datos) ?? await ValidarTablasAsync(datos, null) ?? await ValidarDescuentosAsync(datos)) is { } error)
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
            var cliente = new Cliente { RazonSocial = "", UsuarioAlta = usuarioActual.Nombre };
            Aplicar(cliente, datos);
            cliente.Codigo = pedido ?? ((await contexto.Clientes.MaxAsync(c => (long?)c.CodigoNumero) ?? 0) + 1).ToString(CultureInfo.InvariantCulture);
            contexto.Clientes.Add(cliente);
            try
            {
                await contexto.SaveChangesAsync();
                return Resultado<ClienteDto>.Ok(await ADtoAsync(cliente));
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
        var cliente = await contexto.Clientes.Include(c => c.Descuentos).FirstOrDefaultAsync(c => c.Id == id);
        if (cliente is null)
        {
            return Resultado<ClienteDto>.NoEncontrado();
        }

        if ((Validar(datos) ?? await ValidarVendedorAsync(datos) ?? await ValidarTablasAsync(datos, cliente) ?? await ValidarDescuentosAsync(datos)) is { } error)
        {
            return error;
        }

        if (!string.IsNullOrWhiteSpace(datos.Codigo) && datos.Codigo.Trim() != cliente.Codigo)
        {
            return Resultado<ClienteDto>.Invalido("codigo", "El código de un cliente no se cambia.");
        }

        Aplicar(cliente, datos);
        await contexto.SaveChangesAsync();
        return Resultado<ClienteDto>.Ok(await ADtoAsync(cliente));
    }

    public async Task<Resultado<ClienteDto>> CambiarActivoAsync(Guid id, bool activo)
    {
        var cliente = await contexto.Clientes.Include(c => c.Descuentos).FirstOrDefaultAsync(c => c.Id == id);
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
        return Resultado<ClienteDto>.Ok(await ADtoAsync(cliente));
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

        if (!Enum.GetNames<CondicionVenta>().Contains(d.CondicionHabitual))
        {
            return Resultado<ClienteDto>.Invalido("condicionHabitual", "La condición habitual tiene que ser Contado o CuentaCorriente.");
        }

        if (d.DiasVencidosMaximo is < 0 or > 3650)
        {
            return Resultado<ClienteDto>.Invalido("diasVencidosMaximo", "Los días vencidos van de 0 a 3650. Vacío: no se controla.");
        }

        if (d.PrioridadPedido is < 1 or > 9)
        {
            return Resultado<ClienteDto>.Invalido("prioridadPedido", "La prioridad va de 1 (urgente) a 9.");
        }

        if (d.FechaNacimiento is { Year: < 1900 })
        {
            return Resultado<ClienteDto>.Invalido("fechaNacimiento", "Revisá la fecha de nacimiento.");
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

    /// <summary>La zona y el transporte tienen que estar en su tabla, salvo que sean los que el cliente ya tenía (se dieron de baja después).</summary>
    private async Task<Resultado<ClienteDto>?> ValidarTablasAsync(GuardarClienteDto d, Cliente? actual)
    {
        if (await FaltaAsync(TipoTabla.Zona, d.Zona, actual?.Zona))
        {
            return Resultado<ClienteDto>.Invalido("zona", $"La zona \"{d.Zona!.Trim()}\" no está en Tablas auxiliares.");
        }

        return await FaltaAsync(TipoTabla.Transporte, d.Transporte, actual?.Transporte)
            ? Resultado<ClienteDto>.Invalido("transporte", $"El transporte \"{d.Transporte!.Trim()}\" no está en Tablas auxiliares.")
            : null;

        async Task<bool> FaltaAsync(TipoTabla tipo, string? nombre, string? anterior) =>
            !string.IsNullOrWhiteSpace(nombre) && nombre.Trim() is var n && n != anterior
            && !await contexto.TablasAuxiliares.AnyAsync(t => t.Tipo == tipo && t.Activo && t.Nombre == n);
    }

    private async Task<Resultado<ClienteDto>?> ValidarDescuentosAsync(GuardarClienteDto d)
    {
        if (d.Descuentos is not { Count: > 0 } descuentos)
        {
            return null;
        }

        if (descuentos.Any(x => !Enum.GetNames<TipoDescuentoCliente>().Contains(x.Tipo) || x.Porcentaje is <= 0 or > 100))
        {
            return Falla("Cada descuento es de un rubro, una marca o un artículo, y va de más de 0 a 100 %.");
        }

        if (descuentos.DistinctBy(x => (x.Tipo, x.Id)).Count() != descuentos.Count)
        {
            return Falla("Hay un descuento repetido.");
        }

        var rubros = Ids(TipoDescuentoCliente.Rubro);
        var marcas = Ids(TipoDescuentoCliente.Marca);
        var articulos = Ids(TipoDescuentoCliente.Articulo);
        var existen = (rubros.Count == 0 ? 0 : await contexto.Rubros.CountAsync(r => rubros.Contains(r.Id)))
            + (marcas.Count == 0 ? 0 : await contexto.Marcas.CountAsync(m => marcas.Contains(m.Id)))
            + (articulos.Count == 0 ? 0 : await contexto.Articulos.CountAsync(a => articulos.Contains(a.Id)));
        return existen == descuentos.Count ? null : Falla("Uno de los rubros, marcas o artículos con descuento no existe.");

        List<Guid> Ids(TipoDescuentoCliente tipo) => descuentos.Where(x => x.Tipo == tipo.ToString()).Select(x => x.Id).ToList();

        static Resultado<ClienteDto> Falla(string mensaje) => Resultado<ClienteDto>.Invalido("descuentos", mensaje);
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
        c.Documento = Opcional(d.Documento, 20);
        c.IngresosBrutos = Opcional(d.IngresosBrutos, 30);
        c.Zona = Opcional(d.Zona, ItemTabla.LargoNombre);
        c.Transporte = Opcional(d.Transporte, ItemTabla.LargoNombre);
        c.Vendedor = string.IsNullOrWhiteSpace(d.Vendedor) ? null : d.Vendedor.Trim().ToLowerInvariant();
        c.Barrio = Opcional(d.Barrio, 100);
        c.Celular = Opcional(d.Celular, 100);
        c.FechaNacimiento = d.FechaNacimiento;
        c.Facturable = d.Facturable;
        c.CondicionHabitual = Enum.Parse<CondicionVenta>(d.CondicionHabitual);
        c.CuentaDeshabilitada = d.CuentaDeshabilitada;
        c.DiasVencidosMaximo = d.DiasVencidosMaximo;
        c.ListaFija = d.ListaFija;
        c.VendedorFijo = d.VendedorFijo;
        c.TransporteFijo = d.TransporteFijo;
        c.PrioridadPedido = d.PrioridadPedido;
        if (d.PermisosWeb is { } w)
        {
            c.PermisosWeb = Permiso(w.NotasPedido, PermisosWeb.NotasPedido) | Permiso(w.SaldoCuenta, PermisosWeb.SaldoCuenta)
                | Permiso(w.MovimientosCuenta, PermisosWeb.MovimientosCuenta) | Permiso(w.Precios, PermisosWeb.Precios)
                | Permiso(w.Stock, PermisosWeb.Stock) | Permiso(w.Adicionales, PermisosWeb.Adicionales);
        }

        if (d.Descuentos is { } descuentos)
        {
            var pedidos = descuentos.ToDictionary(x => (Enum.Parse<TipoDescuentoCliente>(x.Tipo), x.Id), x => Math.Round(x.Porcentaje, 4));
            c.Descuentos.RemoveAll(x => !pedidos.ContainsKey((x.Tipo, x.ReferenciaId)));
            foreach (var ((tipo, id), porcentaje) in pedidos)
            {
                if (c.Descuentos.FirstOrDefault(x => x.Tipo == tipo && x.ReferenciaId == id) is { } existente)
                {
                    existente.Porcentaje = porcentaje;
                }
                else
                {
                    c.Descuentos.Add(new DescuentoCliente { ClienteId = c.Id, Tipo = tipo, ReferenciaId = id, Porcentaje = porcentaje });
                }
            }
        }

        static PermisosWeb Permiso(bool tiene, PermisosWeb permiso) => tiene ? permiso : PermisosWeb.Ninguno;
    }

    /// <summary>Cada palabra lista para buscar con ILIKE, en cualquier orden.</summary>
    private static List<string> Palabras(string? texto) =>
        (texto ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(p => $"%{EscaparLike(p)}%").ToList();

    private static string? Opcional(string? texto, int largo) =>
        string.IsNullOrWhiteSpace(texto) ? null : texto.Trim() is var t && t.Length > largo ? t[..largo] : texto.Trim();

    private async Task<ClienteDto> ADtoAsync(Cliente c, CancellationToken ct = default)
    {
        var ultima = await contexto.Comprobantes.AsNoTracking().Visibles(modoActual.Modo)
            .Where(x => x.ClienteId == c.Id && !x.Anulado && x.Tipo == TipoComprobante.Factura)
            .MaxAsync(x => (DateOnly?)x.Fecha, ct);
        var hoy = DateOnly.FromDateTime(reloj.GetLocalNow().DateTime);
        return ADto(c, ultima ?? c.UltimaCompraAnterior, await DescuentosAsync(c, ct), await contexto.BloqueoCuentaAsync(c, modoActual.Modo, hoy, ct));
    }

    /// <summary>Los descuentos con el nombre de su rubro, marca o artículo.</summary>
    private async Task<IReadOnlyList<DescuentoClienteDto>> DescuentosAsync(Cliente c, CancellationToken ct)
    {
        if (c.Descuentos.Count == 0)
        {
            return [];
        }

        var ids = c.Descuentos.Select(d => d.ReferenciaId).ToList();
        var nombres = await contexto.Rubros.Where(r => ids.Contains(r.Id)).Select(r => new { r.Id, Codigo = (string?)null, Nombre = r.Nombre })
            .Concat(contexto.Marcas.Where(m => ids.Contains(m.Id)).Select(m => new { m.Id, Codigo = (string?)null, Nombre = m.Nombre }))
            .Concat(contexto.Articulos.Where(a => ids.Contains(a.Id)).Select(a => new { a.Id, Codigo = (string?)a.Codigo, Nombre = a.Descripcion }))
            .ToDictionaryAsync(x => x.Id, ct);
        return c.Descuentos
            .Select(d => new DescuentoClienteDto(d.Tipo.ToString(), d.ReferenciaId, d.Porcentaje, nombres[d.ReferenciaId].Codigo, nombres[d.ReferenciaId].Nombre))
            .OrderBy(d => d.Tipo).ThenBy(d => d.Descripcion).ToList();
    }

    private static ClienteDto ADto(Cliente c, DateOnly? ultimaCompra, IReadOnlyList<DescuentoClienteDto> descuentos, string? cuentaBloqueada) => new(
        c.Id, c.Codigo, c.RazonSocial, c.NombreFantasia, c.Cuit, c.CondicionIva.ToString(), c.Direccion, c.Localidad, c.Provincia,
        c.CodigoPostal, c.Telefono, c.Email, c.Lista.ToString(), c.Descuento, c.Recargo, c.CuentaCorriente, c.LimiteCredito,
        c.Observaciones, c.Activo, c.CreadoEn, c.Vendedor,
        c.Documento, c.IngresosBrutos, c.Zona, c.Transporte, ultimaCompra,
        c.Barrio, c.Celular, c.FechaNacimiento, c.Facturable, c.CondicionHabitual.ToString(), c.CuentaDeshabilitada, c.DiasVencidosMaximo,
        c.ListaFija, c.VendedorFijo, c.TransporteFijo, c.PrioridadPedido,
        new PermisosWebDto(c.PermisosWeb.HasFlag(PermisosWeb.NotasPedido), c.PermisosWeb.HasFlag(PermisosWeb.SaldoCuenta),
            c.PermisosWeb.HasFlag(PermisosWeb.MovimientosCuenta), c.PermisosWeb.HasFlag(PermisosWeb.Precios),
            c.PermisosWeb.HasFlag(PermisosWeb.Stock), c.PermisosWeb.HasFlag(PermisosWeb.Adicionales)),
        descuentos, c.UsuarioAlta, c.AltaAnterior ?? DateOnly.FromDateTime(c.CreadoEn.LocalDateTime), cuentaBloqueada);

    private static string EscaparLike(string texto) =>
        texto.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");
}
