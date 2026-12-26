using System.Security.Claims;
using ErpRepuestos.Api.Seguridad;
using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Infrastructure.Articulos;
using ErpRepuestos.Infrastructure.Comun;

namespace ErpRepuestos.Api.Articulos;

public static class EndpointsArticulos
{
    public static void MapearArticulos(this IEndpointRouteBuilder app)
    {
        var ver = app.MapGroup("/articulos").RequireAuthorization(Permisos.ArticulosVer);
        var editar = app.MapGroup("/articulos").RequireAuthorization(Permisos.ArticulosEditar);

        ver.MapGet("/", async (ServicioArticulos servicio, [AsParameters] FiltroArticulosDto filtro, ClaimsPrincipal u, CancellationToken ct) =>
            await servicio.BuscarAsync(filtro, ct) is var r && u.VeCostos() ? r : r with { Items = r.Items.Select(a => a.SinCostos()).ToList() });

        ver.MapGet("/elegir", async (string? texto, ServicioArticulos servicio, ClaimsPrincipal u, CancellationToken ct) =>
            await servicio.ElegirAsync(texto, ct) is var r && u.VeCostos() ? r : r with { Articulos = r.Articulos.Select(a => a.SinCostos()).ToList() });

        ver.MapGet("/{id:guid}", async (Guid id, ServicioArticulos servicio, ClaimsPrincipal u, CancellationToken ct) =>
            await servicio.ObtenerAsync(id, ct) is { } a ? Results.Ok(Visible(a, u)) : Results.NotFound());

        ver.MapGet("/inactivos", (string? texto, int? pagina, ServicioArticulos servicio, CancellationToken ct) => servicio.InactivosAsync(texto, pagina, ct));

        editar.MapPost("/activos", async (CambiarActivosDto datos, ServicioArticulos servicio, CancellationToken ct) =>
            Responder(await servicio.CambiarActivosAsync(datos, ct)));

        // Cambia artículos y puede crear marcas: pide los dos permisos.
        editar.MapPost("/marcas", async (CargarMarcasDto datos, ServicioArticulos servicio, CancellationToken ct) =>
            Responder(await servicio.CargarMarcasAsync(datos, ct)))
            .RequireAuthorization(Permisos.ArticulosClasificaciones);

        ver.MapGet("/ubicaciones", (ServicioArticulos servicio, CancellationToken ct) => servicio.UbicacionesAsync(ct));

        ver.MapGet("/proveedores", (ServicioArticulos servicio, CancellationToken ct) => servicio.ProveedoresAsync(ct));

        ver.MapGet("/codigo/{codigo}", async (string codigo, ServicioArticulos servicio, ClaimsPrincipal u, CancellationToken ct) =>
            await servicio.ObtenerPorCodigoAsync(codigo, ct) is { } a ? Results.Ok(Visible(a, u)) : Results.NotFound());

        editar.MapPost("/", async (GuardarArticuloDto datos, ClaimsPrincipal u, ServicioArticulos servicio) =>
            ResponderFicha(u, await servicio.CrearAsync(datos, PartesDe(u)), r => $"/articulos/{r.Id}"));

        // Alcanza con un permiso sobre la ficha: lo que no puede cambiar queda como estaba.
        app.MapPut("/articulos/{id:guid}", async (Guid id, GuardarArticuloDto datos, ClaimsPrincipal u, ServicioArticulos servicio) =>
            ResponderFicha(u, await servicio.EditarAsync(id, datos, PartesDe(u))))
            .RequireAuthorization(Permisos.ArticulosVer).RequiereAlguno(Permisos.DeFichaArticulo);

        editar.MapPost("/{id:guid}/baja", async (Guid id, ClaimsPrincipal u, ServicioArticulos servicio) =>
            ResponderFicha(u, await servicio.CambiarActivoAsync(id, activo: false)));

        editar.MapPost("/{id:guid}/reactivar", async (Guid id, ClaimsPrincipal u, ServicioArticulos servicio) =>
            ResponderFicha(u, await servicio.CambiarActivoAsync(id, activo: true)));

        // La foto se ve también al vender, sin permiso sobre la ficha del artículo.
        app.MapGet("/articulos/{id:guid}/foto", async (Guid id, ServicioArticulos servicio, CancellationToken ct) =>
            await servicio.FotoAsync(id, ct) is { } f ? Results.Ok(f) : Results.NotFound())
            .RequireAuthorization();

        editar.MapPut("/{id:guid}/foto", async (Guid id, FotoArticuloDto datos, ClaimsPrincipal u, ServicioArticulos servicio, CancellationToken ct) =>
            ResponderFicha(u, await servicio.GuardarFotoAsync(id, datos, ct)));

        // Actualización masiva de costos: primero la vista previa, después se aplica.
        var precios = app.MapGroup("/articulos").RequireAuthorization(Permisos.ArticulosPrecios);
        precios.MapPost("/actualizacion-costos/vista-previa", async (ActualizacionCostosDto datos, ServicioActualizacionCostos servicio, CancellationToken ct) =>
            Responder(await servicio.VistaPreviaAsync(datos, ct)));

        precios.MapPost("/actualizacion-costos", async (ActualizacionCostosDto datos, ServicioActualizacionCostos servicio, CancellationToken ct) =>
            Responder(await servicio.AplicarAsync(datos, ct)));

        // Tabla de precios por tramo de costo: la ve quien ve los costos, la cambia quien maneja los precios.
        app.MapGet("/tramos-precio", (ServicioTablaPrecios servicio, CancellationToken ct) => servicio.ListarAsync(ct))
            .RequireAuthorization(Permisos.ArticulosVer).RequiereAlguno(Permisos.DeCostos);
        app.MapPut("/tramos-precio", async (GuardarTramosDto datos, ServicioTablaPrecios servicio, CancellationToken ct) =>
            Responder(await servicio.GuardarAsync(datos, ct)))
            .RequireAuthorization(Permisos.ArticulosPrecios);

        MapearClasificacion<Rubro>(app, "/rubros", n => new Rubro { Nombre = n });
        MapearClasificacion<Familia>(app, "/familias", n => new Familia { Nombre = n });
        MapearClasificacion<Marca>(app, "/marcas", n => new Marca { Nombre = n });

        // Cotización: la ve cualquier usuario logueado; la cambia quien administra la empresa.
        app.MapGet("/cotizacion-dolar", async (ServicioCotizacion servicio, CancellationToken ct) =>
            await servicio.VigenteAsync(ct) is { } c ? Results.Ok(c) : Results.NoContent())
            .RequireAuthorization();
        app.MapGet("/cotizacion-dolar/historial", (ServicioCotizacion servicio, CancellationToken ct) =>
            servicio.HistorialAsync(ct: ct))
            .RequireAuthorization();
        app.MapPost("/cotizacion-dolar", async (NuevaCotizacionDto datos, ServicioCotizacion servicio) =>
            Responder(await servicio.RegistrarAsync(datos.Valor), _ => "/cotizacion-dolar"))
            .RequireAuthorization(Permisos.ConfiguracionEmpresa);
    }

    private static PartesArticulo PartesDe(ClaimsPrincipal u) =>
        new(u.Tiene(Permisos.ArticulosEditar), u.Tiene(Permisos.ArticulosUbicacion), u.Tiene(Permisos.ArticulosPrecios));

    private static ArticuloDto Visible(ArticuloDto a, ClaimsPrincipal u) => u.VeCostos() ? a : a.SinCostos();

    /// <summary>Al guardar se devuelve la ficha: también sin los costos, si no los puede ver.</summary>
    private static IResult ResponderFicha(ClaimsPrincipal u, Resultado<ArticuloDto> resultado, Func<ArticuloDto, string>? ubicacionSiCreado = null) =>
        Responder(resultado.Correcto ? Resultado<ArticuloDto>.Ok(Visible(resultado.Valor!, u)) : resultado, ubicacionSiCreado);

    private static void MapearClasificacion<T>(IEndpointRouteBuilder app, string ruta, Func<string, T> crear)
        where T : Domain.Comun.Entidad, IClasificacion
    {
        // Se eligen en los filtros de ventas, compras y stock: las ve cualquiera.
        var ver = app.MapGroup(ruta).RequireAuthorization();
        var editar = app.MapGroup(ruta).RequireAuthorization(Permisos.ArticulosClasificaciones);

        ver.MapGet("/", (ServicioClasificaciones<T> servicio, bool? inactivos, CancellationToken ct) =>
            servicio.ListarAsync(inactivos ?? false, ct));

        editar.MapPost("/", async (GuardarClasificacionDto datos, ServicioClasificaciones<T> servicio) =>
            Responder(await servicio.CrearAsync(datos, crear), c => $"{ruta}/{c.Id}"));

        editar.MapPut("/{id:guid}", async (Guid id, GuardarClasificacionDto datos, ServicioClasificaciones<T> servicio) =>
            Responder(await servicio.RenombrarAsync(id, datos)));

        editar.MapPost("/{id:guid}/baja", async (Guid id, ServicioClasificaciones<T> servicio) =>
            Responder(await servicio.CambiarActivoAsync(id, activo: false)));

        editar.MapPost("/{id:guid}/reactivar", async (Guid id, ServicioClasificaciones<T> servicio) =>
            Responder(await servicio.CambiarActivoAsync(id, activo: true)));
    }

    private static IResult Responder<T>(Resultado<T> resultado, Func<T, string>? ubicacionSiCreado = null) => resultado.Falla switch
    {
        null when ubicacionSiCreado is not null => Results.Created(ubicacionSiCreado(resultado.Valor!), resultado.Valor),
        null => Results.Ok(resultado.Valor),
        TipoFalla.NoEncontrado => Results.NotFound(),
        _ => Results.ValidationProblem(resultado.Errores.ToDictionary(), title: "Revisá los datos"),
    };
}
