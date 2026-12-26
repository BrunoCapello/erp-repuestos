using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Contratos.Clientes;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Contratos.Inventario;
using ErpRepuestos.Contratos.Ventas;

namespace ErpRepuestos.Client.Servicios;

/// <summary>Habla con la API por HTTP y guarda el token de la sesión en memoria (nunca en disco).</summary>
/// <param name="otra">Cómo se arma otra conexión a la misma API, para trabajar en dos modos a la vez.</param>
public sealed partial class ClienteApi(HttpClient http, Func<HttpClient>? otra = null) : IClienteApi, IApiUsuarios, IApiRoles, IApiAuditoria, IApiArticulos, IApiStock, IApiClientes, IApiVentas
{
    public Task<ResultadoApi<PaginaDto<ClienteResumenDto>>> BuscarClientesVentaAsync(string texto) =>
        EnviarAsync<PaginaDto<ClienteResumenDto>>(() => http.GetAsync($"/clientes?texto={Uri.EscapeDataString(texto)}&tamano=50"));

    public Task<ResultadoApi<ClienteDto>> ObtenerClienteVentaAsync(Guid id) =>
        EnviarAsync<ClienteDto>(() => http.GetAsync($"/clientes/{id}"));

    public Task<ResultadoApi<BusquedaArticulosDto<ArticuloVentaDto>>> BuscarArticulosVentaAsync(string texto, Guid clienteId, string? lista = null) =>
        EnviarAsync<BusquedaArticulosDto<ArticuloVentaDto>>(() => http.GetAsync(
            $"/ventas/articulos?texto={Uri.EscapeDataString(texto)}&clienteId={clienteId}{ParametroLista(lista)}"));

    public async Task<ResultadoApi<ArticuloVentaDto?>> ArticuloVentaPorCodigoAsync(string codigo, Guid clienteId, string? lista = null) =>
        await ObtenerOpcionalAsync<ArticuloVentaDto>($"/ventas/articulos/codigo/{Uri.EscapeDataString(codigo.Trim())}?clienteId={clienteId}{ParametroLista(lista)}");

    public Task<ResultadoApi<IReadOnlyList<VendedorDto>>> VendedoresAsync() =>
        EnviarAsync<IReadOnlyList<VendedorDto>>(() => http.GetAsync("/ventas/vendedores"));

    public Task<ResultadoApi<SaldoClienteDto>> SaldoCuentaCorrienteAsync(Guid clienteId) =>
        EnviarAsync<SaldoClienteDto>(() => http.GetAsync($"/ventas/clientes/{clienteId}/saldo"));

    private static string ParametroLista(string? lista) => lista is null ? "" : $"&lista={Uri.EscapeDataString(lista)}";

    public Task<ResultadoApi<ComprobanteDto>> ConfirmarComprobanteAsync(NuevoComprobanteDto pedido) =>
        EnviarAsync<ComprobanteDto>(() => http.PostAsJsonAsync("/comprobantes", pedido));

    public Task<ResultadoApi<PlanillaPedidosDto>> NotasPedidoAsync(FiltroNotasPedidoDto f) =>
        EnviarAsync<PlanillaPedidosDto>(() => http.GetAsync("/comprobantes/notas-pedido" + Consulta(
            ("texto", f.Texto), ("desde", f.Desde), ("hasta", f.Hasta), ("porEntrega", f.PorEntrega), ("vendedor", f.Vendedor),
            ("sinEmpezar", f.SinEmpezar), ("enProceso", f.EnProceso), ("preparados", f.Preparados), ("finalizados", f.Finalizados), ("anulados", f.Anulados),
            ("pagina", f.Pagina), ("tamanoPagina", f.TamanoPagina))));

    public Task<ResultadoApi<ComprobanteDto>> AnularComprobanteAsync(Guid id, string? motivo = null) =>
        EnviarAsync<ComprobanteDto>(() => http.PostAsJsonAsync($"/comprobantes/{id}/anular", new AnularDto(motivo)));

    public Task<ResultadoApi<PaginaDto<ComprobanteResumenDto>>> BuscarComprobantesAsync(FiltroComprobantesDto f) =>
        EnviarAsync<PaginaDto<ComprobanteResumenDto>>(() => http.GetAsync("/comprobantes" + Consulta(
            ("desde", f.Desde), ("hasta", f.Hasta), ("clienteId", f.ClienteId), ("tipo", f.Tipo), ("texto", f.Texto),
            ("sinFacturar", f.SinFacturar), ("pagina", f.Pagina), ("tamanoPagina", f.TamanoPagina))));

    public Task<ResultadoApi<ConsultaVentasDto>> ConsultarVentasAsync(FiltroConsultaVentasDto f) =>
        EnviarAsync<ConsultaVentasDto>(() => http.GetAsync("/ventas/consulta" + Consulta(
            ("desde", f.Desde), ("hasta", f.Hasta), ("circuito", f.Circuito), ("texto", f.Texto),
            ("vendedor", f.Vendedor))));

    public Task<ResultadoApi<LibroIvaDto>> LibroIvaVentasAsync(FiltroLibroIvaDto filtro) => LibroIvaAsync("/ventas/libro-iva", filtro);

    public Task<ResultadoApi<LibroIvaDto>> LibroIvaComprasAsync(FiltroLibroIvaDto filtro) => LibroIvaAsync("/compras/libro-iva", filtro);

    private Task<ResultadoApi<LibroIvaDto>> LibroIvaAsync(string ruta, FiltroLibroIvaDto f) =>
        EnviarAsync<LibroIvaDto>(() => http.GetAsync(ruta + Consulta(
            ("desde", f.Desde), ("hasta", f.Hasta), ("texto", f.Texto), ("tipo", f.Tipo), ("letra", f.Letra),
            ("condicion", f.Condicion), ("provincia", f.Provincia), ("localidad", f.Localidad), ("zona", f.Zona), ("vendedor", f.Vendedor),
            ("depositoId", f.DepositoId))));

    public Task<ResultadoApi<IReadOnlyList<ItemTablaDto>>> ListarTablaAsync(string tipo, bool inactivos = false) =>
        EnviarAsync<IReadOnlyList<ItemTablaDto>>(() => http.GetAsync($"/tablas/{tipo}" + Consulta(("inactivos", inactivos))));

    public Task<ResultadoApi<ItemTablaDto>> GuardarItemTablaAsync(string tipo, Guid? id, GuardarItemTablaDto datos) =>
        EnviarAsync<ItemTablaDto>(() => id is null
            ? http.PostAsJsonAsync($"/tablas/{tipo}", datos)
            : http.PutAsJsonAsync($"/tablas/{tipo}/{id}", datos));

    public Task<ResultadoApi<ItemTablaDto>> CambiarActivoItemTablaAsync(string tipo, Guid id, bool activo) =>
        EnviarAsync<ItemTablaDto>(() => http.PostAsync($"/tablas/{tipo}/{id}/{(activo ? "reactivar" : "baja")}", null));

    /// <summary>Arma "?a=1&amp;b=2" con lo que tenga valor. Fechas en aaaa-mm-dd y números con punto.</summary>
    private static string Consulta(params (string Nombre, object? Valor)[] parametros)
    {
        var partes = parametros
            .Select(p => (p.Nombre, Texto: p.Valor switch
            {
                null => null,
                DateOnly d => d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                bool b => b ? "true" : "false",
                IFormattable n => n.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
                var o => o.ToString()?.Trim(),
            }))
            .Where(p => !string.IsNullOrEmpty(p.Texto))
            .Select(p => $"{p.Nombre}={Uri.EscapeDataString(p.Texto!)}");
        var texto = string.Join("&", partes);
        return texto.Length == 0 ? "" : "?" + texto;
    }

    public Task<ResultadoApi<ComprobanteDto>> ObtenerComprobanteAsync(Guid id) =>
        EnviarAsync<ComprobanteDto>(() => http.GetAsync($"/comprobantes/{id}"));

    public Task<ResultadoApi<ComprobanteDto>> EditarNotaPedidoAsync(Guid id, EditarNotaPedidoDto datos) =>
        EnviarAsync<ComprobanteDto>(() => http.PutAsJsonAsync($"/comprobantes/{id}/nota-pedido", datos));

    public async Task<ResultadoApi<ClienteApi>> EntrarEnModoAsync(string modo, string? clave)
    {
        var nueva = new ClienteApi(otra?.Invoke() ?? new HttpClient { BaseAddress = http.BaseAddress, Timeout = http.Timeout }, otra);
        var r = await nueva.ObtenerTokenYSesionAsync(() => http.PostAsJsonAsync("/auth/modo", new CambioModoDto(modo, clave)));
        return r.Correcto ? ResultadoApi<ClienteApi>.Ok(nueva) : ResultadoApi<ClienteApi>.Falla(r.Error!);
    }

    public Task<ResultadoApi<IReadOnlyList<PendienteFacturarDto>>> PendientesAsync(Guid clienteId) =>
        EnviarAsync<IReadOnlyList<PendienteFacturarDto>>(() => http.GetAsync($"/comprobantes/pendientes?clienteId={clienteId}"));

    public Task<ResultadoApi<EstadoClavesModoDto>> EstadoClavesModoAsync() =>
        EnviarAsync<EstadoClavesModoDto>(() => http.GetAsync("/configuracion/claves-modo"));

    public Task<ResultadoApi<EstadoClavesModoDto>> GuardarClavesModoAsync(ClavesModoDto claves) =>
        EnviarAsync<EstadoClavesModoDto>(() => http.PutAsJsonAsync("/configuracion/claves-modo", claves));

    /// <summary>GET que devuelve null si el servidor contesta 404 (no existe).</summary>
    private async Task<ResultadoApi<T?>> ObtenerOpcionalAsync<T>(string ruta)
        where T : class
    {
        try
        {
            using var respuesta = await http.GetAsync(ruta);
            if (respuesta.StatusCode == HttpStatusCode.NotFound)
            {
                return ResultadoApi<T?>.Ok(null);
            }

            if (!respuesta.IsSuccessStatusCode)
            {
                return ResultadoApi<T?>.Falla(await LeerErrorAsync(respuesta));
            }

            return ResultadoApi<T?>.Ok(await respuesta.Content.ReadFromJsonAsync<T>());
        }
        catch (HttpRequestException)
        {
            return ResultadoApi<T?>.Falla($"No se pudo conectar con el servidor ({http.BaseAddress}).");
        }
        catch (TaskCanceledException)
        {
            return ResultadoApi<T?>.Falla("El servidor tardó demasiado en responder.");
        }
    }

    public async Task<ResultadoApi<Sesion>> IngresarAsync(string usuario, string clave)
    {
        CerrarSesion();
        return await ObtenerTokenYSesionAsync(() => http.PostAsJsonAsync("/auth/ingresar", new { usuario, clave }));
    }

    public Task<ResultadoApi<Sesion>> CambiarClaveAsync(string claveActual, string claveNueva) =>
        ObtenerTokenYSesionAsync(() => http.PostAsJsonAsync("/auth/cambiar-clave", new { claveActual, claveNueva }));

    public async Task<string?> ObtenerReglasClaveAsync()
    {
        try
        {
            return (await http.GetFromJsonAsync<Reglas>("/auth/reglas-clave"))?.Descripcion;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            return null;
        }
    }

    public void CerrarSesion() => http.DefaultRequestHeaders.Authorization = null;

    public async Task<ResultadoApi<IReadOnlyList<UsuarioDto>>> ListarUsuariosAsync() =>
        await EnviarAsync<IReadOnlyList<UsuarioDto>>(() => http.GetAsync("/usuarios"));

    public async Task<ResultadoApi<IReadOnlyList<string>>> ListarRolesAsync() =>
        await EnviarAsync<IReadOnlyList<string>>(() => http.GetAsync("/usuarios/roles"));

    public Task<ResultadoApi<UsuarioDto>> CrearUsuarioAsync(CrearUsuarioDto datos) =>
        EnviarAsync<UsuarioDto>(() => http.PostAsJsonAsync("/usuarios", datos));

    public Task<ResultadoApi<UsuarioDto>> EditarUsuarioAsync(Guid id, EditarUsuarioDto datos) =>
        EnviarAsync<UsuarioDto>(() => http.PutAsJsonAsync($"/usuarios/{id}", datos));

    public Task<ResultadoApi<UsuarioDto>> DarDeBajaUsuarioAsync(Guid id) =>
        EnviarAsync<UsuarioDto>(() => http.PostAsync($"/usuarios/{id}/baja", null));

    public Task<ResultadoApi<UsuarioDto>> ReactivarUsuarioAsync(Guid id) =>
        EnviarAsync<UsuarioDto>(() => http.PostAsync($"/usuarios/{id}/reactivar", null));

    public Task<ResultadoApi<UsuarioDto>> ResetearClaveAsync(Guid id, string claveNueva) =>
        EnviarAsync<UsuarioDto>(() => http.PostAsJsonAsync($"/usuarios/{id}/resetear-clave", new ResetearClaveDto(claveNueva)));

    public Task<ResultadoApi<UsuarioDto>> DesbloquearUsuarioAsync(Guid id) =>
        EnviarAsync<UsuarioDto>(() => http.PostAsync($"/usuarios/{id}/desbloquear", null));

    public async Task<ResultadoApi<IReadOnlyList<RolDto>>> ListarRolesConPermisosAsync() =>
        await EnviarAsync<IReadOnlyList<RolDto>>(() => http.GetAsync("/roles"));

    public async Task<ResultadoApi<IReadOnlyList<PermisoDto>>> CatalogoDePermisosAsync() =>
        await EnviarAsync<IReadOnlyList<PermisoDto>>(() => http.GetAsync("/roles/permisos"));

    public Task<ResultadoApi<RolDto>> CrearRolAsync(GuardarRolDto datos) =>
        EnviarAsync<RolDto>(() => http.PostAsJsonAsync("/roles", datos));

    public Task<ResultadoApi<RolDto>> EditarRolAsync(Guid id, GuardarRolDto datos) =>
        EnviarAsync<RolDto>(() => http.PutAsJsonAsync($"/roles/{id}", datos));

    public async Task<ResultadoApi<bool>> BorrarRolAsync(Guid id)
    {
        try
        {
            using var respuesta = await http.DeleteAsync($"/roles/{id}");
            return respuesta.IsSuccessStatusCode
                ? ResultadoApi<bool>.Ok(true)
                : ResultadoApi<bool>.Falla(await LeerErrorAsync(respuesta));
        }
        catch (HttpRequestException)
        {
            return ResultadoApi<bool>.Falla($"No se pudo conectar con el servidor ({http.BaseAddress}).");
        }
        catch (TaskCanceledException)
        {
            return ResultadoApi<bool>.Falla("El servidor tardó demasiado en responder.");
        }
    }

    public Task<ResultadoApi<FiltrosAuditoriaDto>> FiltrosAuditoriaAsync() =>
        EnviarAsync<FiltrosAuditoriaDto>(() => http.GetAsync("/auditoria/filtros"));

    public Task<ResultadoApi<PaginaDto<RegistroAuditoriaDto>>> ConsultarAuditoriaAsync(
        DateTimeOffset? desde, DateTimeOffset? hasta, string? usuario, string? accion, string? entidad, int pagina, int tamano)
    {
        var parametros = new List<string> { $"pagina={pagina}", $"tamano={tamano}" };
        void Agregar(string nombre, string? valor)
        {
            if (!string.IsNullOrEmpty(valor))
            {
                parametros.Add($"{nombre}={Uri.EscapeDataString(valor)}");
            }
        }

        Agregar("desde", desde?.ToString("O"));
        Agregar("hasta", hasta?.ToString("O"));
        Agregar("usuario", usuario);
        Agregar("accion", accion);
        Agregar("entidad", entidad);
        return EnviarAsync<PaginaDto<RegistroAuditoriaDto>>(() => http.GetAsync("/auditoria?" + string.Join("&", parametros)));
    }

    public Task<ResultadoApi<PaginaDto<ArticuloResumenDto>>> BuscarArticulosAsync(FiltroArticulosDto filtro)
    {
        var parametros = new List<string>();
        void Agregar(string nombre, string? valor)
        {
            if (!string.IsNullOrWhiteSpace(valor))
            {
                parametros.Add($"{nombre}={Uri.EscapeDataString(valor)}");
            }
        }

        Agregar("texto", filtro.Texto);
        Agregar("soloDestacados", filtro.SoloDestacados == true ? "true" : null);
        Agregar("soloInactivos", filtro.SoloInactivos == true ? "true" : null);
        Agregar("rubro", filtro.Rubro?.ToString());
        Agregar("familia", filtro.Familia?.ToString());
        Agregar("marca", filtro.Marca?.ToString());
        Agregar("inactivos", filtro.Inactivos == true ? "true" : null);
        Agregar("codigoDesde", filtro.CodigoDesde?.ToString(CultureInfo.InvariantCulture));
        Agregar("codigoHasta", filtro.CodigoHasta?.ToString(CultureInfo.InvariantCulture));
        Agregar("altaDesde", filtro.AltaDesde?.ToString("O"));
        Agregar("altaHasta", filtro.AltaHasta?.ToString("O"));
        Agregar("soloWeb", filtro.SoloWeb == true ? "true" : null);
        Agregar("pagina", filtro.Pagina?.ToString(CultureInfo.InvariantCulture));
        Agregar("tamano", filtro.Tamano?.ToString(CultureInfo.InvariantCulture));
        Agregar("codigoBarras", filtro.CodigoBarras);
        Agregar("proveedor", filtro.Proveedor?.ToString());
        return EnviarAsync<PaginaDto<ArticuloResumenDto>>(() => http.GetAsync("/articulos?" + string.Join("&", parametros)));
    }

    public Task<ResultadoApi<BusquedaArticulosDto<ArticuloResumenDto>>> ElegirArticuloAsync(string texto) =>
        EnviarAsync<BusquedaArticulosDto<ArticuloResumenDto>>(() => http.GetAsync($"/articulos/elegir?texto={Uri.EscapeDataString(texto)}"));

    public Task<ResultadoApi<IReadOnlyList<OpcionProveedorDto>>> ProveedoresDeArticulosAsync() =>
        EnviarAsync<IReadOnlyList<OpcionProveedorDto>>(() => http.GetAsync("/articulos/proveedores"));

    public Task<ResultadoApi<ArticuloDto>> ObtenerArticuloAsync(Guid id) =>
        EnviarAsync<ArticuloDto>(() => http.GetAsync($"/articulos/{id}"));

    public async Task<ResultadoApi<ArticuloDto?>> ObtenerArticuloPorCodigoAsync(string codigo)
    {
        try
        {
            using var respuesta = await http.GetAsync($"/articulos/codigo/{Uri.EscapeDataString(codigo)}");
            if (respuesta.StatusCode == HttpStatusCode.NotFound)
            {
                return ResultadoApi<ArticuloDto?>.Ok(null);
            }

            return respuesta.IsSuccessStatusCode
                ? ResultadoApi<ArticuloDto?>.Ok(await respuesta.Content.ReadFromJsonAsync<ArticuloDto>())
                : ResultadoApi<ArticuloDto?>.Falla(await LeerErrorAsync(respuesta));
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            return ResultadoApi<ArticuloDto?>.Falla($"No se pudo conectar con el servidor ({http.BaseAddress}).");
        }
    }

    public async Task<ResultadoApi<IReadOnlyList<string>>> ListarUbicacionesAsync() =>
        await EnviarAsync<IReadOnlyList<string>>(() => http.GetAsync("/articulos/ubicaciones"));

    public Task<ResultadoApi<ArticuloDto>> CrearArticuloAsync(GuardarArticuloDto datos) =>
        EnviarAsync<ArticuloDto>(() => http.PostAsJsonAsync("/articulos", datos));

    public Task<ResultadoApi<ArticuloDto>> EditarArticuloAsync(Guid id, GuardarArticuloDto datos) =>
        EnviarAsync<ArticuloDto>(() => http.PutAsJsonAsync($"/articulos/{id}", datos));

    public Task<ResultadoApi<FotoArticuloDto>> FotoArticuloAsync(Guid id) =>
        EnviarAsync<FotoArticuloDto>(() => http.GetAsync($"/articulos/{id}/foto"));

    public Task<ResultadoApi<ArticuloDto>> GuardarFotoArticuloAsync(Guid id, byte[]? foto) =>
        EnviarAsync<ArticuloDto>(() => http.PutAsJsonAsync($"/articulos/{id}/foto", new FotoArticuloDto(foto)));

    public Task<ResultadoApi<PaginaDto<ArticuloInactivoDto>>> ArticulosInactivosAsync(string? texto, int pagina) =>
        LeerAsync<PaginaDto<ArticuloInactivoDto>>($"/articulos/inactivos?pagina={pagina}&texto={Uri.EscapeDataString(texto ?? "")}");

    public Task<ResultadoApi<CambioActivosDto>> CambiarActivosAsync(CambiarActivosDto datos) =>
        EnviarAsync<CambioActivosDto>(() => http.PostAsJsonAsync("/articulos/activos", datos));

    public Task<ResultadoApi<CargaMarcasDto>> CargarMarcasAsync(CargarMarcasDto datos) =>
        EnviarAsync<CargaMarcasDto>(() => http.PostAsJsonAsync("/articulos/marcas", datos));

    public Task<ResultadoApi<ArticuloDto>> CambiarActivoArticuloAsync(Guid id, bool activo) =>
        EnviarAsync<ArticuloDto>(() => http.PostAsync($"/articulos/{id}/{(activo ? "reactivar" : "baja")}", null));

    public Task<ResultadoApi<LugaresClientesDto>> LugaresClientesAsync() => LeerAsync<LugaresClientesDto>("/clientes/lugares");

    public Task<ResultadoApi<PaginaDto<ClienteResumenDto>>> BuscarClientesAsync(FiltroClientesDto filtro)
    {
        var parametros = new List<string>();
        void Agregar(string nombre, string? valor)
        {
            if (!string.IsNullOrWhiteSpace(valor))
            {
                parametros.Add($"{nombre}={Uri.EscapeDataString(valor)}");
            }
        }

        Agregar("texto", filtro.Texto);
        Agregar("localidad", filtro.Localidad);
        Agregar("provincia", filtro.Provincia);
        Agregar("zona", filtro.Zona);
        Agregar("vendedor", filtro.Vendedor);
        Agregar("condicionIva", filtro.CondicionIva);
        Agregar("lista", filtro.Lista);
        Agregar("inactivos", filtro.Inactivos == true ? "true" : null);
        Agregar("pagina", filtro.Pagina?.ToString(CultureInfo.InvariantCulture));
        Agregar("tamano", filtro.Tamano?.ToString(CultureInfo.InvariantCulture));
        return EnviarAsync<PaginaDto<ClienteResumenDto>>(() => http.GetAsync($"/clientes?{string.Join('&', parametros)}"));
    }

    public Task<ResultadoApi<ClienteDto>> ObtenerClienteAsync(Guid id) =>
        EnviarAsync<ClienteDto>(() => http.GetAsync($"/clientes/{id}"));

    public Task<ResultadoApi<ClienteDto>> CrearClienteAsync(GuardarClienteDto datos) =>
        EnviarAsync<ClienteDto>(() => http.PostAsJsonAsync("/clientes", datos));

    public Task<ResultadoApi<ClienteDto>> EditarClienteAsync(Guid id, GuardarClienteDto datos) =>
        EnviarAsync<ClienteDto>(() => http.PutAsJsonAsync($"/clientes/{id}", datos));

    public Task<ResultadoApi<ClienteDto>> CambiarActivoClienteAsync(Guid id, bool activo) =>
        EnviarAsync<ClienteDto>(() => http.PostAsync($"/clientes/{id}/{(activo ? "reactivar" : "baja")}", null));

    public async Task<ResultadoApi<IReadOnlyList<ClasificacionDto>>> ListarClasificacionAsync(string tipo, bool inactivos) =>
        await EnviarAsync<IReadOnlyList<ClasificacionDto>>(() => http.GetAsync($"/{tipo}{(inactivos ? "?inactivos=true" : "")}"));

    public Task<ResultadoApi<ClasificacionDto>> CrearClasificacionAsync(string tipo, string nombre) =>
        EnviarAsync<ClasificacionDto>(() => http.PostAsJsonAsync($"/{tipo}", new GuardarClasificacionDto(nombre)));

    public Task<ResultadoApi<ClasificacionDto>> RenombrarClasificacionAsync(string tipo, Guid id, string nombre) =>
        EnviarAsync<ClasificacionDto>(() => http.PutAsJsonAsync($"/{tipo}/{id}", new GuardarClasificacionDto(nombre)));

    public Task<ResultadoApi<ClasificacionDto>> CambiarActivoClasificacionAsync(string tipo, Guid id, bool activo) =>
        EnviarAsync<ClasificacionDto>(() => http.PostAsync($"/{tipo}/{id}/{(activo ? "reactivar" : "baja")}", null));

    public async Task<ResultadoApi<IReadOnlyList<TramoPrecioDto>>> ListarTramosAsync() =>
        await EnviarAsync<IReadOnlyList<TramoPrecioDto>>(() => http.GetAsync("/tramos-precio"));

    public async Task<ResultadoApi<IReadOnlyList<TramoPrecioDto>>> GuardarTramosAsync(IReadOnlyList<TramoPrecioEditadoDto> tramos) =>
        await EnviarAsync<IReadOnlyList<TramoPrecioDto>>(() => http.PutAsJsonAsync("/tramos-precio", new GuardarTramosDto(tramos)));

    public Task<ResultadoApi<VistaPreviaCostosDto>> VistaPreviaCostosAsync(ActualizacionCostosDto pedido) =>
        EnviarAsync<VistaPreviaCostosDto>(() => http.PostAsJsonAsync("/articulos/actualizacion-costos/vista-previa", pedido));

    public Task<ResultadoApi<ResultadoActualizacionCostosDto>> ActualizarCostosAsync(ActualizacionCostosDto pedido) =>
        EnviarAsync<ResultadoActualizacionCostosDto>(() => http.PostAsJsonAsync("/articulos/actualizacion-costos", pedido));

    public async Task<ResultadoApi<CotizacionDto?>> CotizacionVigenteAsync()
    {
        try
        {
            using var respuesta = await http.GetAsync("/cotizacion-dolar");
            if (respuesta.StatusCode == HttpStatusCode.NoContent)
            {
                return ResultadoApi<CotizacionDto?>.Ok(null);
            }

            return respuesta.IsSuccessStatusCode
                ? ResultadoApi<CotizacionDto?>.Ok(await respuesta.Content.ReadFromJsonAsync<CotizacionDto>())
                : ResultadoApi<CotizacionDto?>.Falla(await LeerErrorAsync(respuesta));
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            return ResultadoApi<CotizacionDto?>.Falla($"No se pudo conectar con el servidor ({http.BaseAddress}).");
        }
    }

    public async Task<ResultadoApi<IReadOnlyList<CotizacionDto>>> HistorialCotizacionAsync() =>
        await EnviarAsync<IReadOnlyList<CotizacionDto>>(() => http.GetAsync("/cotizacion-dolar/historial"));

    public Task<ResultadoApi<CotizacionDto>> RegistrarCotizacionAsync(decimal valor) =>
        EnviarAsync<CotizacionDto>(() => http.PostAsJsonAsync("/cotizacion-dolar", new NuevaCotizacionDto(valor)));

    /// <summary>Hace un pedido con el token de la sesión y devuelve el cuerpo, o un mensaje de error legible.</summary>
    public async Task<ResultadoApi<IReadOnlyList<DepositoDto>>> ListarDepositosAsync() =>
        await EnviarAsync<IReadOnlyList<DepositoDto>>(() => http.GetAsync("/depositos"));

    public Task<ResultadoApi<ConsultaStockDto>> ConsultarStockAsync(FiltroStockDto filtro)
    {
        var parametros = new List<string>();
        void Agregar(string nombre, string? valor)
        {
            if (!string.IsNullOrEmpty(valor))
            {
                parametros.Add($"{nombre}={Uri.EscapeDataString(valor)}");
            }
        }

        Agregar("fecha", filtro.Fecha?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        Agregar("costo", filtro.Costo);
        Agregar("texto", filtro.Texto);
        Agregar("codigoDesde", filtro.CodigoDesde?.ToString(CultureInfo.InvariantCulture));
        Agregar("codigoHasta", filtro.CodigoHasta?.ToString(CultureInfo.InvariantCulture));
        Agregar("marca", filtro.Marca?.ToString());
        Agregar("familia", filtro.Familia?.ToString());
        Agregar("rubro", filtro.Rubro?.ToString());
        Agregar("deposito", filtro.Deposito?.ToString());
        Agregar("menorACero", filtro.MenorACero == true ? "true" : null);
        Agregar("igualACero", filtro.IgualACero == true ? "true" : null);
        Agregar("mayorACero", filtro.MayorACero == true ? "true" : null);
        Agregar("bajoMinimo", filtro.BajoMinimo == true ? "true" : null);
        return EnviarAsync<ConsultaStockDto>(() => http.GetAsync("/stock?" + string.Join("&", parametros)));
    }

    public Task<ResultadoApi<StockArticuloDetalleDto>> StockDeArticuloAsync(Guid articuloId) =>
        EnviarAsync<StockArticuloDetalleDto>(() => http.GetAsync($"/stock/articulo/{articuloId}"));

    public async Task<ResultadoApi<IReadOnlyList<MovimientoStockDto>>> MovimientosStockAsync(Guid articuloId) =>
        await EnviarAsync<IReadOnlyList<MovimientoStockDto>>(() => http.GetAsync($"/stock/articulo/{articuloId}/movimientos"));

    public Task<ResultadoApi<StockArticuloDetalleDto>> AjustarStockAsync(NuevoAjusteStockDto ajuste) =>
        EnviarAsync<StockArticuloDetalleDto>(() => http.PostAsJsonAsync("/stock/ajustes", ajuste));

    private async Task<ResultadoApi<T>> EnviarAsync<T>(Func<Task<HttpResponseMessage>> pedido)
    {
        try
        {
            using var respuesta = await pedido();
            if (!respuesta.IsSuccessStatusCode)
            {
                return ResultadoApi<T>.Falla(await LeerErrorAsync(respuesta));
            }

            return ResultadoApi<T>.Ok((await respuesta.Content.ReadFromJsonAsync<T>())!);
        }
        catch (HttpRequestException)
        {
            return ResultadoApi<T>.Falla($"No se pudo conectar con el servidor ({http.BaseAddress}).");
        }
        catch (TaskCanceledException)
        {
            return ResultadoApi<T>.Falla("El servidor tardó demasiado en responder.");
        }
    }

    private async Task<ResultadoApi<Sesion>> ObtenerTokenYSesionAsync(Func<Task<HttpResponseMessage>> pedido)
    {
        try
        {
            using var respuesta = await pedido();
            if (!respuesta.IsSuccessStatusCode)
            {
                return ResultadoApi<Sesion>.Falla(await LeerErrorAsync(respuesta));
            }

            var token = await respuesta.Content.ReadFromJsonAsync<Token>();
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token!.AccessToken);

            var sesion = await http.GetFromJsonAsync<Sesion>("/auth/yo");
            return ResultadoApi<Sesion>.Ok(sesion!);
        }
        catch (HttpRequestException)
        {
            return ResultadoApi<Sesion>.Falla($"No se pudo conectar con el servidor ({http.BaseAddress}).");
        }
        catch (TaskCanceledException)
        {
            return ResultadoApi<Sesion>.Falla("El servidor tardó demasiado en responder.");
        }
    }

    /// <summary>Saca un mensaje legible de una respuesta de error (problem details de ASP.NET).</summary>
    private static async Task<string> LeerErrorAsync(HttpResponseMessage respuesta)
    {
        try
        {
            using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
            var raiz = json.RootElement;
            if (raiz.TryGetProperty("errors", out var errores))
            {
                return string.Join("\n", errores.EnumerateObject()
                    .SelectMany(e => e.Value.EnumerateArray())
                    .Select(e => e.GetString()));
            }

            if (raiz.TryGetProperty("detail", out var detalle) && detalle.GetString() is { } texto)
            {
                return texto;
            }
        }
        catch (JsonException)
        {
        }

        return respuesta.StatusCode switch
        {
            HttpStatusCode.Unauthorized => "Usuario o clave incorrectos.",
            HttpStatusCode.Forbidden => "No tenés permiso para hacer esto.",
            HttpStatusCode.NotFound => "El registro no existe (puede que otro usuario lo haya borrado).",
            _ => $"Error del servidor ({(int)respuesta.StatusCode}).",
        };
    }

    private sealed record Token(string AccessToken);

    private sealed record Reglas(string Descripcion);
}
