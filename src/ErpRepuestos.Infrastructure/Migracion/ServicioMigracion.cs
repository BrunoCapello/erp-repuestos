using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Domain.Clientes;
using ErpRepuestos.Domain.Ventas;
using ErpRepuestos.Domain.Configuracion;
using ErpRepuestos.Domain.Compras;
using ErpRepuestos.Domain.Comun;
using ErpRepuestos.Infrastructure.Clientes;
using ErpRepuestos.Domain.Inventario;
using ErpRepuestos.Infrastructure.Auditoria;
using ErpRepuestos.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace ErpRepuestos.Infrastructure.Migracion;

/// <summary>Un artículo tal como viene del sistema anterior, ya pasado a nuestros tipos.</summary>
/// <param name="MargenPublico">% sobre el costo de la lista pública en el sistema anterior.</param>
/// <param name="Stock">Stock actual (todo en el depósito central).</param>
/// <param name="Codigo">Tal como estaba escrito: "09940" y "9940" son dos artículos distintos.</param>
/// <param name="Ubicacion">Estante o casillero donde se guarda (ej. "10D").</param>
/// <param name="DescuentoMaximoPublico">Tope de descuento de la lista; 0 o vacío = sin tope.</param>
public sealed record ArticuloOrigen(
    string Codigo,
    string Descripcion,
    string? Rubro,
    string? Marca,
    Moneda Moneda,
    decimal Costo,
    decimal? MargenPublico,
    decimal? MargenMayorista,
    bool Activo,
    bool PermiteStockNegativo,
    decimal StockMinimo,
    decimal Stock,
    string? Ubicacion = null,
    decimal? MargenMecanicos = null,
    decimal? DescuentoMaximoPublico = null,
    decimal? DescuentoMaximoMayorista = null,
    decimal? DescuentoMaximoMecanicos = null,
    decimal StockOptimo = 0,
    decimal StockMaximo = 0);

/// <summary>Un cliente tal como viene del sistema anterior, ya pasado a nuestros tipos.</summary>
/// <param name="Codigo">Tal como estaba escrito: "0944" y "944" son dos clientes distintos.</param>
/// <param name="Cuit">Como venga escrito; si no es válido se descarta con un aviso.</param>
public sealed record ClienteOrigen(
    string Codigo,
    string RazonSocial,
    string? NombreFantasia,
    string? Cuit,
    CondicionIva CondicionIva,
    string? Direccion,
    string? Localidad,
    string? Provincia,
    string? CodigoPostal,
    string? Telefono,
    string? Email,
    ListaPrecio Lista,
    decimal Descuento,
    decimal Recargo,
    bool CuentaCorriente,
    decimal? LimiteCredito,
    string? Observaciones,
    bool Activo,
    string? Documento = null,
    string? IngresosBrutos = null,
    string? Zona = null,
    string? Transporte = null,
    DateOnly? UltimaCompra = null,
    string? Barrio = null,
    DateOnly? FechaNacimiento = null,
    DateOnly? FechaAlta = null,
    string? UsuarioAlta = null,
    bool Facturable = true,
    CondicionVenta CondicionHabitual = CondicionVenta.CuentaCorriente,
    bool CuentaDeshabilitada = false,
    int? DiasVencidosMaximo = null,
    bool ListaFija = false,
    bool VendedorFijo = false,
    bool TransporteFijo = false,
    int? PrioridadPedido = null,
    PermisosWeb PermisosWeb = PermisosWeb.Ninguno,
    string? Celular = null);

/// <summary>Un proveedor tal como viene del sistema anterior.</summary>
public sealed record ProveedorOrigen(
    string Codigo,
    string RazonSocial,
    string? NombreFantasia,
    string? Cuit,
    CondicionIva CondicionIva,
    string? IngresosBrutos,
    string? Direccion,
    string? Localidad,
    string? Provincia,
    string? CodigoPostal,
    string? Telefono,
    string? Email,
    bool CuentaCorriente,
    int? DiasVencimiento,
    decimal? LimiteCredito,
    decimal Bonificacion,
    string? Observaciones,
    bool Activo);

/// <summary>Qué proveedor trae cada artículo en el sistema anterior.</summary>
/// <param name="CodigoArticulo">El código que le da el proveedor.</param>
/// <param name="UltimoIngreso">La fecha de la última compra de ese artículo a ese proveedor.</param>
/// <param name="Precio">El de la lista del proveedor, sin IVA.</param>
public sealed record ArticuloProveedorOrigen(string Articulo, string Proveedor, string? CodigoArticulo, DateOnly? UltimoIngreso,
    decimal? Precio = null, bool PrecioEnDolares = false, DateOnly? VigenciaPrecio = null);

public sealed record DatosOrigen(IReadOnlyList<ArticuloOrigen> Articulos, decimal? CotizacionDolar, IReadOnlyList<ClienteOrigen>? Clientes = null,
    IReadOnlyList<ProveedorOrigen>? Proveedores = null, IReadOnlyList<ArticuloProveedorOrigen>? ProveedoresDeArticulos = null);

/// <param name="UsarMargenesDeOrigen">Si cada artículo conserva su % del sistema anterior como margen propio; si no, mandan los tramos.</param>
/// <param name="Simular">Hace todo y al final lo deshace: sirve para ver el informe sin cambiar la base.</param>
public sealed record OpcionesMigracion(bool UsarMargenesDeOrigen = true, bool Simular = false);

public sealed record InformeMigracion(
    int ArticulosNuevos,
    int ArticulosActualizados,
    int ArticulosSinCambios,
    int RubrosNuevos,
    int MarcasNuevas,
    int AjustesDeStock,
    bool CotizacionCargada,
    IReadOnlyList<string> Avisos,
    bool Simulado,
    int ClientesNuevos = 0,
    int ClientesActualizados = 0,
    int ClientesSinCambios = 0,
    int ProveedoresNuevos = 0,
    int ProveedoresActualizados = 0,
    int ProveedoresSinCambios = 0,
    int VinculosNuevos = 0,
    int VinculosActualizados = 0,
    int VinculosSinCambios = 0);

/// <summary>
/// Pasa los artículos, los clientes y los proveedores del sistema anterior a esta base. Se puede correr varias veces: los artículos se buscan por código
/// (letra por letra, así "09940" y "9940" quedan separados)
/// y se actualizan; el stock solo se toca si es distinto, con un movimiento "Saldo inicial". Todo va en una transacción:
/// o entra todo o nada.
/// </summary>
public sealed class ServicioMigracion(ErpDbContext contexto, IUsuarioActual usuario, TimeProvider reloj)
{
    public const int LargoDescripcion = 200;

    public async Task<InformeMigracion> ImportarAsync(DatosOrigen origen, OpcionesMigracion opciones, CancellationToken ct = default)
    {
        var avisos = new List<string>();
        await using var transaccion = await contexto.Database.BeginTransactionAsync(ct);

        var (rubros, rubrosNuevos) = await ClasificacionesAsync(contexto.Rubros, origen.Articulos.Select(a => a.Rubro), n => new Rubro { Nombre = n }, ct);
        var (marcas, marcasNuevas) = await ClasificacionesAsync(contexto.Marcas, origen.Articulos.Select(a => a.Marca), n => new Marca { Nombre = n }, ct);

        var cotizacionCargada = false;
        if (origen.CotizacionDolar is > 0 and var valor && !await contexto.CotizacionesDolar.AnyAsync(ct))
        {
            contexto.CotizacionesDolar.Add(new CotizacionDolar { Fecha = reloj.GetUtcNow(), Valor = Math.Round(valor, 4), Usuario = usuario.Nombre });
            cotizacionCargada = true;
        }

        var existentes = await contexto.Articulos.ToDictionaryAsync(a => a.Codigo, ct);
        int nuevos = 0, actualizados = 0, iguales = 0, siguenInactivos = 0, siguenConMarca = 0;
        var articulos = new List<(Articulo Articulo, ArticuloOrigen Origen)>();
        var vistos = new HashSet<string>(StringComparer.Ordinal);
        foreach (var leido in origen.Articulos)
        {
            var o = leido with { Codigo = leido.Codigo.Trim() };
            if (!Articulo.CodigoValido(o.Codigo) || o.Codigo.All(c => c == '0'))
            {
                avisos.Add($"Se salteó \"{Limpiar(o.Descripcion)}\": el código \"{o.Codigo}\" no es un número válido.");
                continue;
            }

            if (!vistos.Add(o.Codigo))
            {
                avisos.Add($"Se salteó \"{Limpiar(o.Descripcion)}\": el código {o.Codigo} está repetido en el origen.");
                continue;
            }

            var descripcion = Limpiar(o.Descripcion);
            if (descripcion.Length == 0)
            {
                avisos.Add($"El artículo {o.Codigo} no tiene descripción: se cargó como \"Sin descripción\".");
                descripcion = "Sin descripción";
            }
            else if (descripcion.Length > LargoDescripcion)
            {
                avisos.Add($"La descripción del artículo {o.Codigo} se recortó a {LargoDescripcion} letras.");
                descripcion = descripcion[..LargoDescripcion];
            }

            var nuevo = !existentes.TryGetValue(o.Codigo, out var articulo);
            articulo ??= new Articulo { Codigo = o.Codigo, Descripcion = descripcion };
            if (nuevo)
            {
                existentes[o.Codigo] = articulo;
            }

            var costo = Math.Round(Math.Max(o.Costo, 0), 4, MidpointRounding.AwayFromZero);
            if (o.Costo < 0)
            {
                avisos.Add($"El artículo {o.Codigo} tenía costo negativo: quedó en cero.");
            }

            var antes = nuevo ? null : Huella(articulo);
            articulo.Descripcion = descripcion;
            articulo.RubroId = Id(rubros, o.Rubro);
            // La marca que se le puso acá no se pierde porque el sistema anterior no la tenga.
            if (!Marca.Definida(o.Marca) && articulo.MarcaId is { } actual && actual != Id(marcas, Marca.SinDefinir))
            {
                siguenConMarca++;
            }
            else
            {
                articulo.MarcaId = Id(marcas, o.Marca);
            }

            if (nuevo || articulo.MonedaCosto != o.Moneda || articulo.Costo != costo)
            {
                articulo.MarcarCambioDeCosto(reloj.GetUtcNow());
            }

            articulo.MonedaCosto = o.Moneda;
            articulo.Costo = costo;
            articulo.MargenPublico = opciones.UsarMargenesDeOrigen ? Margen(o.MargenPublico) : null;
            articulo.MargenMayorista = opciones.UsarMargenesDeOrigen ? Margen(o.MargenMayorista) : null;
            articulo.MargenMecanicos = opciones.UsarMargenesDeOrigen ? Margen(o.MargenMecanicos) : null;
            articulo.PermiteStockNegativo = o.PermiteStockNegativo;
            articulo.StockMinimo = Math.Round(Math.Max(o.StockMinimo, 0), 3);
            articulo.StockOptimo = Math.Max(articulo.StockMinimo, Math.Round(o.StockOptimo, 3)) is var optimo && o.StockOptimo > 0 ? optimo : 0;
            articulo.StockMaximo = o.StockMaximo > 0 ? Math.Max(Math.Max(articulo.StockMinimo, articulo.StockOptimo), Math.Round(o.StockMaximo, 3)) : 0;
            articulo.Ubicacion = Ubicacion(o.Ubicacion);
            articulo.DescuentoMaximoPublico = DescuentoMaximo(o.DescuentoMaximoPublico);
            articulo.DescuentoMaximoMayorista = DescuentoMaximo(o.DescuentoMaximoMayorista);
            articulo.DescuentoMaximoMecanicos = DescuentoMaximo(o.DescuentoMaximoMecanicos);
            // Uno que acá se pasó a inactivo sigue así aunque el sistema anterior lo tenga activo.
            if (!o.Activo)
            {
                articulo.DarDeBaja();
            }
            else if (!articulo.Activo)
            {
                siguenInactivos++;
            }

            if (nuevo)
            {
                contexto.Articulos.Add(articulo);
                nuevos++;
            }
            else if (!Equals(antes, Huella(articulo)))
            {
                actualizados++;
            }
            else
            {
                iguales++;
            }

            articulos.Add((articulo, o));
        }

        if (siguenInactivos > 0)
        {
            avisos.Add($"{siguenInactivos} artículos están activos en el sistema anterior e inactivos acá: siguen inactivos.");
        }

        if (siguenConMarca > 0)
        {
            avisos.Add($"{siguenConMarca} artículos no tienen marca en el sistema anterior y acá sí: conservan la de acá.");
        }

        await contexto.SaveChangesAsync(ct);
        var ajustes = await StockAsync(articulos, ct);
        var (clientesNuevos, clientesActualizados, clientesIguales) = await ClientesAsync(origen.Clientes ?? [], avisos, ct);
        var (proveedoresNuevos, proveedoresActualizados, proveedoresIguales) = await ProveedoresAsync(origen.Proveedores ?? [], avisos, ct);
        await contexto.SaveChangesAsync(ct);
        var (vinculosNuevos, vinculosActualizados, vinculosIguales) = await VinculosAsync(origen.ProveedoresDeArticulos ?? [], ct);
        await contexto.SaveChangesAsync(ct);

        if (opciones.Simular)
        {
            await transaccion.RollbackAsync(ct);
        }
        else
        {
            await transaccion.CommitAsync(ct);
        }

        contexto.ChangeTracker.Clear();
        return new InformeMigracion(nuevos, actualizados, iguales, rubrosNuevos, marcasNuevas, ajustes, cotizacionCargada, avisos, opciones.Simular,
            clientesNuevos, clientesActualizados, clientesIguales, proveedoresNuevos, proveedoresActualizados, proveedoresIguales,
            vinculosNuevos, vinculosActualizados, vinculosIguales);
    }

    /// <summary>Deja el stock del depósito central igual al del origen, con un movimiento por cada diferencia.</summary>
    private async Task<int> StockAsync(List<(Articulo Articulo, ArticuloOrigen Origen)> articulos, CancellationToken ct)
    {
        var deposito = await contexto.Depositos.OrderByDescending(d => d.Principal).ThenBy(d => d.Nombre).FirstAsync(d => d.Activo, ct);
        var actuales = await contexto.Stock.Where(s => s.DepositoId == deposito.Id).ToDictionaryAsync(s => s.ArticuloId, ct);
        var hoy = DateOnly.FromDateTime(reloj.GetLocalNow().DateTime);
        var cotizacion = await contexto.CotizacionesDolar.OrderByDescending(c => c.Fecha).ThenByDescending(c => c.Id)
            .Select(c => c.Valor).FirstOrDefaultAsync(ct);
        var tabla = new TablaPrecios([], cotizacion);
        var ajustes = 0;
        foreach (var (articulo, o) in articulos)
        {
            var objetivo = Math.Round(o.Stock, 3, MidpointRounding.AwayFromZero);
            actuales.TryGetValue(articulo.Id, out var fila);
            var anterior = fila?.Cantidad ?? 0;
            if (anterior == objetivo)
            {
                continue;
            }

            if (fila is null)
            {
                fila = new StockDeposito { ArticuloId = articulo.Id, DepositoId = deposito.Id };
                contexto.Stock.Add(fila);
            }

            fila.Cantidad = objetivo;
            contexto.MovimientosStock.Add(new MovimientoStock
            {
                ArticuloId = articulo.Id,
                DepositoId = deposito.Id,
                Fecha = hoy,
                RegistradoEn = reloj.GetUtcNow(),
                Usuario = usuario.Nombre,
                Tipo = TipoMovimientoStock.Conteo,
                Motivo = MotivoMovimientoStock.SaldoInicial,
                Cantidad = objetivo - anterior,
                StockAnterior = anterior,
                StockNuevo = objetivo,
                CostoUnitario = Math.Round(tabla.CostoEnPesos(articulo), 4, MidpointRounding.AwayFromZero),
                Observaciones = "Stock traído del sistema anterior",
            });
            ajustes++;
        }

        return ajustes;
    }

    /// <summary>Los clientes se buscan por código (letra por letra) y se actualizan.</summary>
    private async Task<(int Nuevos, int Actualizados, int Iguales)> ClientesAsync(IReadOnlyList<ClienteOrigen> origen, List<string> avisos, CancellationToken ct)
    {
        if (origen.Count == 0)
        {
            return (0, 0, 0);
        }

        var existentes = await contexto.Clientes.ToDictionaryAsync(c => c.Codigo, ct);
        await SumarATablaAsync(TipoTabla.Zona, origen.Select(o => Propio(o.Zona, 100)), ct);
        await SumarATablaAsync(TipoTabla.Transporte, origen.Select(o => Propio(o.Transporte, 100)), ct);
        var vistos = new HashSet<string>(StringComparer.Ordinal);
        int nuevos = 0, actualizados = 0, iguales = 0;
        foreach (var leido in origen)
        {
            var o = leido with { Codigo = leido.Codigo.Trim() };
            var razon = Limpiar(o.RazonSocial);
            if (!CodigoVisible.Valido(o.Codigo) || !vistos.Add(o.Codigo))
            {
                avisos.Add($"Se salteó el cliente \"{razon}\": el código \"{o.Codigo}\" no es válido o está repetido.");
                continue;
            }

            if (razon.Length == 0)
            {
                razon = "Sin razón social";
                avisos.Add($"El cliente {o.Codigo} no tiene razón social: se cargó como \"{razon}\".");
            }

            var cuit = ServicioClientes.NormalizarCuit(o.Cuit);
            if (cuit is not null && !ServicioClientes.CuitValido(cuit))
            {
                avisos.Add($"El CUIT del cliente {o.Codigo} no es válido (\"{o.Cuit?.Trim()}\"): quedó vacío.");
                cuit = null;
            }

            var nuevo = !existentes.TryGetValue(o.Codigo, out var cliente);
            cliente ??= new Cliente { Codigo = o.Codigo, RazonSocial = razon };
            var antes = nuevo ? null : Huella(cliente);
            cliente.RazonSocial = Cortar(razon, 200)!;
            cliente.NombreFantasia = Cortar(o.NombreFantasia, 200);
            cliente.Cuit = cuit;
            cliente.CondicionIva = o.CondicionIva;
            cliente.Direccion = Cortar(o.Direccion, 200);
            cliente.Localidad = Cortar(o.Localidad, 100);
            cliente.Provincia = Cortar(o.Provincia, 100);
            cliente.CodigoPostal = Cortar(o.CodigoPostal, 20);
            cliente.Telefono = Cortar(o.Telefono, 100);
            cliente.Email = Cortar(o.Email, 200);
            cliente.Lista = o.Lista;
            cliente.Descuento = Math.Clamp(Math.Round(o.Descuento, 4), 0, 100);
            cliente.Recargo = Math.Max(Math.Round(o.Recargo, 4), 0);
            cliente.CuentaCorriente = o.CuentaCorriente;
            cliente.LimiteCredito = o.LimiteCredito is > 0 and var l ? Math.Round(l, 2) : null;
            cliente.Observaciones = Cortar(o.Observaciones, 2000);
            cliente.Documento = Propio(o.Documento, 20);
            cliente.IngresosBrutos = Propio(o.IngresosBrutos, 30);
            cliente.Zona = Propio(o.Zona, 100);
            cliente.Transporte = Propio(o.Transporte, 100);
            cliente.UltimaCompraAnterior = o.UltimaCompra is { Year: > 2000 } u ? u : null;
            cliente.Barrio = Propio(o.Barrio, 100);
            cliente.Celular = Propio(o.Celular, 100);
            cliente.FechaNacimiento = o.FechaNacimiento is { Year: > 1900 } n && n < DateOnly.FromDateTime(DateTime.Today) ? n : null;
            cliente.AltaAnterior = o.FechaAlta is { Year: > 1900 } alta ? alta : null;
            cliente.UsuarioAlta = Propio(o.UsuarioAlta, 50);
            cliente.Facturable = o.Facturable;
            cliente.CondicionHabitual = o.CondicionHabitual;
            cliente.CuentaDeshabilitada = o.CuentaDeshabilitada;
            // El anterior no deja el campo vacío: para "no controlar" se ponía 10000. Y 0 es que nunca se cargó.
            cliente.DiasVencidosMaximo = o.DiasVencidosMaximo is > 0 and < 3650 ? o.DiasVencidosMaximo : null;
            cliente.ListaFija = o.ListaFija;
            cliente.VendedorFijo = o.VendedorFijo;
            cliente.TransporteFijo = o.TransporteFijo;
            cliente.PrioridadPedido = o.PrioridadPedido is >= 1 and <= 9 ? o.PrioridadPedido : null;
            cliente.PermisosWeb = o.PermisosWeb;
            if (o.Activo)
            {
                cliente.Reactivar();
            }
            else
            {
                cliente.DarDeBaja();
            }

            if (nuevo)
            {
                contexto.Clientes.Add(cliente);
                existentes[o.Codigo] = cliente;
                nuevos++;
            }
            else if (!Equals(antes, Huella(cliente)))
            {
                actualizados++;
            }
            else
            {
                iguales++;
            }
        }

        return (nuevos, actualizados, iguales);
    }

    /// <summary>Igual que los clientes: se buscan por código y se actualizan.</summary>
    private async Task<(int Nuevos, int Actualizados, int Iguales)> ProveedoresAsync(IReadOnlyList<ProveedorOrigen> origen, List<string> avisos, CancellationToken ct)
    {
        var existentes = await contexto.Proveedores.ToDictionaryAsync(p => p.Codigo, ct);
        var vistos = new HashSet<string>(StringComparer.Ordinal);
        int nuevos = 0, actualizados = 0, iguales = 0;
        foreach (var o in origen)
        {
            var codigo = o.Codigo.Trim();
            var razon = Cortar(o.RazonSocial, 200) ?? "Sin razón social";
            if (!CodigoVisible.Valido(codigo) || !vistos.Add(codigo))
            {
                avisos.Add($"Se salteó el proveedor \"{razon}\": el código \"{codigo}\" no es válido o está repetido.");
                continue;
            }

            var cuit = ServicioClientes.NormalizarCuit(o.Cuit);
            if (cuit is not null && !ServicioClientes.CuitValido(cuit))
            {
                avisos.Add($"El CUIT del proveedor {codigo} no es válido (\"{o.Cuit?.Trim()}\"): quedó vacío.");
                cuit = null;
            }

            var nuevo = !existentes.TryGetValue(codigo, out var proveedor);
            proveedor ??= new Proveedor { Codigo = codigo, RazonSocial = razon };
            var antes = nuevo ? null : Huella(proveedor);
            proveedor.RazonSocial = razon;
            proveedor.NombreFantasia = Cortar(o.NombreFantasia, 200);
            proveedor.Cuit = cuit;
            proveedor.CondicionIva = o.CondicionIva;
            proveedor.IngresosBrutos = Cortar(o.IngresosBrutos, 50);
            proveedor.Direccion = Cortar(o.Direccion, 200);
            proveedor.Localidad = Cortar(o.Localidad, 100);
            proveedor.Provincia = Cortar(o.Provincia, 100);
            proveedor.CodigoPostal = Cortar(o.CodigoPostal, 20);
            proveedor.Telefono = Cortar(o.Telefono, 100);
            proveedor.Email = Cortar(o.Email, 200);
            proveedor.CuentaCorriente = o.CuentaCorriente;
            proveedor.DiasVencimiento = o.DiasVencimiento is > 0 and <= 720 ? o.DiasVencimiento : null;
            proveedor.LimiteCredito = o.LimiteCredito is > 0 and var l ? Math.Round(l, 2) : null;
            proveedor.Bonificacion = Math.Clamp(Math.Round(o.Bonificacion, 4), 0, 100);
            proveedor.Observaciones = Cortar(o.Observaciones, 2000);
            if (o.Activo)
            {
                proveedor.Reactivar();
            }
            else
            {
                proveedor.DarDeBaja();
            }

            if (nuevo)
            {
                contexto.Proveedores.Add(proveedor);
                nuevos++;
            }
            else if (!Equals(antes, Huella(proveedor)))
            {
                actualizados++;
            }
            else
            {
                iguales++;
            }
        }

        return (nuevos, actualizados, iguales);
    }

    /// <summary>
    /// Une cada artículo con sus proveedores. Los que se hayan agregado a mano en el ERP no se tocan, y un código vacío en el
    /// origen no borra el que esté cargado.
    /// </summary>
    private async Task<(int Nuevos, int Actualizados, int Iguales)> VinculosAsync(IReadOnlyList<ArticuloProveedorOrigen> origen, CancellationToken ct)
    {
        if (origen.Count == 0)
        {
            return (0, 0, 0);
        }

        var articulos = await contexto.Articulos.Select(a => new { a.Codigo, a.Id }).ToDictionaryAsync(a => a.Codigo, a => a.Id, ct);
        var proveedores = await contexto.Proveedores.Select(p => new { p.Codigo, p.Id }).ToDictionaryAsync(p => p.Codigo, p => p.Id, ct);
        var existentes = await contexto.ArticulosProveedor.ToDictionaryAsync(v => (v.ArticuloId, v.ProveedorId), ct);
        int nuevos = 0, actualizados = 0, iguales = 0;
        foreach (var grupo in origen.GroupBy(o => (Articulo: o.Articulo.Trim(), Proveedor: o.Proveedor.Trim())))
        {
            // Los artículos y proveedores que se saltearon ya tienen su aviso.
            if (!articulos.TryGetValue(grupo.Key.Articulo, out var articulo) || !proveedores.TryGetValue(grupo.Key.Proveedor, out var proveedor))
            {
                continue;
            }

            var codigo = grupo.Select(o => Cortar(o.CodigoArticulo, ArticuloProveedor.LargoMaximoCodigo)).FirstOrDefault(c => c is not null);
            var ingreso = grupo.Max(o => o.UltimoIngreso);
            var lista = grupo.Where(o => o.Precio > 0).MaxBy(o => o.VigenciaPrecio);
            var nuevo = !existentes.TryGetValue((articulo, proveedor), out var vinculo);
            vinculo ??= new ArticuloProveedor { ArticuloId = articulo, ProveedorId = proveedor };
            var antes = (vinculo.CodigoArticulo, vinculo.UltimoIngresoAnterior, vinculo.Precio, vinculo.MonedaPrecio);

            // Un precio cargado en el ERP después de esa vigencia es más nuevo: queda.
            if (lista is not null && !(vinculo.VigenciaPrecio > (lista.VigenciaPrecio ?? DateOnly.MinValue)))
            {
                vinculo.PonerPrecio(Math.Round(lista.Precio!.Value, 4), lista.PrecioEnDolares ? Moneda.Dolares : Moneda.Pesos, lista.VigenciaPrecio);
            }

            vinculo.CodigoArticulo = codigo ?? vinculo.CodigoArticulo;
            vinculo.UltimoIngresoAnterior = ingreso ?? vinculo.UltimoIngresoAnterior;
            if (nuevo)
            {
                contexto.ArticulosProveedor.Add(vinculo);
                nuevos++;
            }
            else if (antes == (vinculo.CodigoArticulo, vinculo.UltimoIngresoAnterior, vinculo.Precio, vinculo.MonedaPrecio))
            {
                iguales++;
            }
            else
            {
                actualizados++;
            }
        }

        return (nuevos, actualizados, iguales);
    }

    private static object Huella(Proveedor p) =>
        (p.RazonSocial, p.NombreFantasia, p.Cuit, p.CondicionIva, p.IngresosBrutos, p.Direccion, p.Localidad, p.Provincia, p.CodigoPostal,
            (p.Telefono, p.Email, p.CuentaCorriente, p.DiasVencimiento, p.LimiteCredito, p.Bonificacion, p.Observaciones, p.Activo));

    private static string? Cortar(string? texto, int largo) =>
        Limpiar(texto) is { Length: > 0 } t ? t.Length > largo ? t[..largo] : t : null;

    /// <summary>Un dato que de verdad se cargó: los guiones, los ceros y los "NUEVA ZONA" con que rellena el sistema anterior no cuentan.</summary>
    private static string? Propio(string? texto, int largo) =>
        Cortar(texto, largo) is { } t && t.Any(c => char.IsLetterOrDigit(c) && c != '0') && !t.StartsWith("NUEVA ", StringComparison.OrdinalIgnoreCase)
            && !t.StartsWith("NUEVO ", StringComparison.OrdinalIgnoreCase) ? t : null;

    /// <summary>Agrega a una tabla auxiliar los nombres que no estén.</summary>
    private async Task SumarATablaAsync(TipoTabla tipo, IEnumerable<string?> nombres, CancellationToken ct)
    {
        var cargados = await contexto.TablasAuxiliares.Where(t => t.Tipo == tipo).Select(t => new { t.Codigo, t.Nombre }).ToListAsync(ct);
        var estan = cargados.Select(t => t.Nombre).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var nuevos = nombres.OfType<string>().Where(estan.Add).Order(StringComparer.CurrentCultureIgnoreCase).ToList();
        contexto.TablasAuxiliares.AddRange(nuevos.Zip(ItemTabla.CodigosLibres(cargados.Select(t => t.Codigo)),
            (nombre, codigo) => new ItemTabla { Tipo = tipo, Codigo = codigo, Nombre = nombre }));
    }

    private static object Huella(Cliente c) =>
        (c.RazonSocial, c.NombreFantasia, c.Cuit, c.CondicionIva, c.Direccion, c.Localidad, c.Provincia, c.CodigoPostal,
            (c.Telefono, c.Email, c.Lista, c.Descuento, c.Recargo, c.CuentaCorriente, c.LimiteCredito, c.Observaciones, c.Activo,
                (c.Documento, c.IngresosBrutos, c.Zona, c.Transporte, c.UltimaCompraAnterior,
                    (c.Barrio, c.Celular, c.FechaNacimiento, c.AltaAnterior, c.UsuarioAlta, c.Facturable, c.CondicionHabitual, c.CuentaDeshabilitada,
                        c.DiasVencidosMaximo, c.ListaFija, c.VendedorFijo, c.TransporteFijo, c.PrioridadPedido, c.PermisosWeb))));

    private static async Task<(Dictionary<string, Guid> PorNombre, int Nuevas)> ClasificacionesAsync<T>(
        DbSet<T> tabla, IEnumerable<string?> nombres, Func<string, T> crear, CancellationToken ct)
        where T : class, IClasificacion
    {
        var porNombre = (await tabla.ToListAsync(ct)).ToDictionary(c => c.Nombre.ToUpperInvariant(), c => c.Id);
        var nuevas = 0;
        foreach (var nombre in nombres.Select(n => Limpiar(n)).Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var clave = nombre.ToUpperInvariant();
            if (!porNombre.ContainsKey(clave))
            {
                var nueva = crear(nombre.Length > 100 ? nombre[..100] : nombre);
                tabla.Add(nueva);
                porNombre[clave] = nueva.Id;
                nuevas++;
            }
        }

        return (porNombre, nuevas);
    }

    private static Guid? Id(Dictionary<string, Guid> porNombre, string? nombre) =>
        Limpiar(nombre) is { Length: > 0 } n && porNombre.TryGetValue(n.ToUpperInvariant(), out var id) ? id : null;

    /// <summary>Los márgenes fuera de rango (por ejemplo -100 %) no se usan: manda la tabla.</summary>
    private static decimal? Margen(decimal? margen) =>
        margen is { } m && m > -100 && m < 100_000 ? Math.Round(m, 4, MidpointRounding.AwayFromZero) : null;

    /// <summary>Un porcentaje de descuento: 0, vacío o fuera de 0-100 se toma como que no hay.</summary>
    private static decimal? DescuentoMaximo(decimal? porcentaje) =>
        porcentaje is { } p && p > 0 && p <= 100 ? Math.Round(p, 2, MidpointRounding.AwayFromZero) : null;

    /// <summary>Vacío o "-" es sin ubicación.</summary>
    private static string? Ubicacion(string? texto) =>
        Limpiar(texto).ToUpperInvariant() is { Length: > 0 } u && u != "-"
            ? u.Length > Articulo.LargoMaximoUbicacion ? u[..Articulo.LargoMaximoUbicacion] : u
            : null;

    private static string Limpiar(string? texto) => string.Join(' ', (texto ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Los datos que trae la migración, para saber si un artículo cambió (los decimales se comparan por valor, no por cantidad de ceros).</summary>
    private static object Huella(Articulo a) =>
        (a.Descripcion, a.RubroId, a.MarcaId, a.MonedaCosto, a.Costo, a.MargenPublico, a.MargenMayorista, a.MargenMecanicos, a.PermiteStockNegativo, a.StockMinimo, a.Activo,
            a.Ubicacion, a.DescuentoMaximoPublico, a.DescuentoMaximoMayorista, a.DescuentoMaximoMecanicos, a.StockOptimo, a.StockMaximo);
}
