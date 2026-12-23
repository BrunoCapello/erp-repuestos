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

        ver.MapGet("/", (ServicioArticulos servicio, [AsParameters] FiltroArticulosDto filtro, CancellationToken ct) =>
            servicio.BuscarAsync(filtro, ct));

        ver.MapGet("/elegir", (string? texto, ServicioArticulos servicio, CancellationToken ct) => servicio.ElegirAsync(texto, ct));

        ver.MapGet("/{id:guid}", async (Guid id, ServicioArticulos servicio, CancellationToken ct) =>
            await servicio.ObtenerAsync(id, ct) is { } a ? Results.Ok(a) : Results.NotFound());

        ver.MapGet("/ubicaciones", (ServicioArticulos servicio, CancellationToken ct) => servicio.UbicacionesAsync(ct));

        ver.MapGet("/proveedores", (ServicioArticulos servicio, CancellationToken ct) => servicio.ProveedoresAsync(ct));

        ver.MapGet("/codigo/{codigo}", async (string codigo, ServicioArticulos servicio, CancellationToken ct) =>
            await servicio.ObtenerPorCodigoAsync(codigo, ct) is { } a ? Results.Ok(a) : Results.NotFound());

        editar.MapPost("/", async (GuardarArticuloDto datos, ClaimsPrincipal u, ServicioArticulos servicio) =>
            Responder(await servicio.CrearAsync(datos, PartesDe(u)), r => $"/articulos/{r.Id}"));

        // Alcanza con un permiso sobre la ficha: lo que no puede cambiar queda como estaba.
        app.MapPut("/articulos/{id:guid}", async (Guid id, GuardarArticuloDto datos, ClaimsPrincipal u, ServicioArticulos servicio) =>
            Responder(await servicio.EditarAsync(id, datos, PartesDe(u))))
            .RequireAuthorization(Permisos.ArticulosVer).RequiereAlguno(Permisos.DeFichaArticulo);

        editar.MapPost("/{id:guid}/baja", async (Guid id, ServicioArticulos servicio) =>
            Responder(await servicio.CambiarActivoAsync(id, activo: false)));

        editar.MapPost("/{id:guid}/reactivar", async (Guid id, ServicioArticulos servicio) =>
            Responder(await servicio.CambiarActivoAsync(id, activo: true)));

        // La foto se ve también al vender, sin permiso sobre la ficha del artículo.
        app.MapGet("/articulos/{id:guid}/foto", async (Guid id, ServicioArticulos servicio, CancellationToken ct) =>
            await servicio.FotoAsync(id, ct) is { } f ? Results.Ok(f) : Results.NotFound())
            .RequireAuthorization();

        editar.MapPut("/{id:guid}/foto", async (Guid id, FotoArticuloDto datos, ServicioArticulos servicio, CancellationToken ct) =>
            Responder(await servicio.GuardarFotoAsync(id, datos, ct)));

        // Actualización masiva de costos: primero la vista previa, después se aplica.
        var precios = app.MapGroup("/articulos").RequireAuthorization(Permisos.ArticulosPrecios);
        precios.MapPost("/actualizacion-costos/vista-previa", async (ActualizacionCostosDto datos, ServicioActualizacionCostos servicio, CancellationToken ct) =>
            Responder(await servicio.VistaPreviaAsync(datos, ct)));

        precios.MapPost("/actualizacion-costos", async (ActualizacionCostosDto datos, ServicioActualizacionCostos servicio, CancellationToken ct) =>
            Responder(await servicio.AplicarAsync(datos, ct)));

        // Tabla de precios por tramo de costo: la ve quien ve artículos, la cambia quien maneja los precios.
        app.MapGet("/tramos-precio", (ServicioTablaPrecios servicio, CancellationToken ct) => servicio.ListarAsync(ct))
            .RequireAuthorization(Permisos.ArticulosVer);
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
