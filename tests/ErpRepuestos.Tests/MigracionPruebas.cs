using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Domain.Inventario;
using ErpRepuestos.Infrastructure;
using ErpRepuestos.Infrastructure.Auditoria;
using ErpRepuestos.Infrastructure.Migracion;
using ErpRepuestos.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ErpRepuestos.Tests;

/// <summary>El importador desde el sistema anterior, con datos inventados.</summary>
public sealed class MigracionPruebas(BaseDeDatosDePrueba bd) : IClassFixture<BaseDeDatosDePrueba>, IAsyncLifetime
{
    private ApiDePrueba api = null!;
    private ServiceProvider servicios = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        // La API crea la base (migraciones y depósito central), como en una instalación real.
        api = new ApiDePrueba(bd.CadenaConexion);
        await api.ComoAdminAsync();
        var coleccion = new ServiceCollection();
        coleccion.AgregarInfraestructura(bd.CadenaConexion);
        coleccion.AddScoped<IUsuarioActual, UsuarioSistema>();
        servicios = coleccion.BuildServiceProvider();
    }

    public async ValueTask DisposeAsync()
    {
        await servicios.DisposeAsync();
        await api.DisposeAsync();
    }

    private static ArticuloOrigen A(int codigo, string descripcion, decimal stock = 0, string? original = null, bool activo = true,
        Moneda moneda = Moneda.Pesos, decimal costo = 100, decimal? margen = 50) =>
        new(codigo, descripcion, "FRENOS", "MARCA UNO", moneda, costo, margen, margen / 2, activo, true, 0, stock, original ?? codigo.ToString());

    [Fact]
    public async Task Importa_articulos_clasificaciones_stock_y_cotizacion_y_se_puede_repetir()
    {
        var datos = new DatosOrigen(
        [
            A(7001, "Cubierta  delantera   2.75-18", stock: 12),
            A(7002, "Cámara 300-17", stock: 4.5m, moneda: Moneda.Dolares, costo: 1.234567m, margen: 140),
            A(7003, "Artículo viejo", activo: false),
        ], 1500);

        var simulado = await Importar(datos, new OpcionesMigracion(Simular: true));
        Assert.Equal(3, simulado.ArticulosNuevos);
        await using (var alcance = servicios.CreateAsyncScope())
        {
            Assert.False(await Contexto(alcance).Articulos.AnyAsync(a => a.Codigo == 7001, Ct));
        }

        var informe = await Importar(datos, new OpcionesMigracion());
        Assert.Equal((3, 1, 1, 2, true), (informe.ArticulosNuevos, informe.RubrosNuevos, informe.MarcasNuevas, informe.AjustesDeStock, informe.CotizacionCargada));

        await using (var alcance = servicios.CreateAsyncScope())
        {
            var contexto = Contexto(alcance);
            var cubierta = await contexto.Articulos.Include(a => a.Rubro).Include(a => a.Marca).SingleAsync(a => a.Codigo == 7001, Ct);
            Assert.Equal("Cubierta delantera 2.75-18", cubierta.Descripcion);
            Assert.Equal(("FRENOS", "MARCA UNO", 50m, 25m), (cubierta.Rubro!.Nombre, cubierta.Marca!.Nombre, cubierta.MargenPublico!.Value, cubierta.MargenMayorista!.Value));
            var camara = await contexto.Articulos.SingleAsync(a => a.Codigo == 7002, Ct);
            Assert.Equal((Moneda.Dolares, 1.2346m), (camara.MonedaCosto, camara.Costo));
            Assert.False((await contexto.Articulos.SingleAsync(a => a.Codigo == 7003, Ct)).Activo);
            Assert.Equal(12m, (await contexto.Stock.SingleAsync(s => s.ArticuloId == cubierta.Id, Ct)).Cantidad);
            var movimiento = await contexto.MovimientosStock.SingleAsync(m => m.ArticuloId == camara.Id, Ct);
            Assert.Equal((MotivoMovimientoStock.SaldoInicial, 4.5m), (movimiento.Motivo, movimiento.StockNuevo));
        }

        // Volver a correrlo no cambia nada; si cambió el stock en el origen, se ajusta solo la diferencia.
        var repetido = await Importar(datos, new OpcionesMigracion());
        Assert.Equal((0, 0, 3, 0, false), (repetido.ArticulosNuevos, repetido.ArticulosActualizados, repetido.ArticulosSinCambios, repetido.AjustesDeStock, repetido.CotizacionCargada));
        var conCambios = await Importar(datos with { Articulos = [A(7001, "Cubierta delantera 2.75-18", stock: 10), datos.Articulos[1], datos.Articulos[2]] }, new OpcionesMigracion());
        Assert.Equal(1, conCambios.AjustesDeStock);
    }

    [Fact]
    public async Task Un_codigo_con_cero_adelante_que_choca_recibe_otro_numero_y_queda_como_alternativo()
    {
        var datos = new DatosOrigen(
        [
            A(8100, "Lubricante de cadena", stock: 3, original: "08100"),
            A(8100, "Kit de plásticos", original: "8100"),
            A(8101, "Bujía"),
        ], null);

        var informe = await Importar(datos, new OpcionesMigracion());

        var aviso = Assert.Single(informe.Avisos);
        Assert.Contains("08100", aviso);
        await using var alcance = servicios.CreateAsyncScope();
        var contexto = Contexto(alcance);
        Assert.Equal("Kit de plásticos", (await contexto.Articulos.SingleAsync(a => a.Codigo == 8100, Ct)).Descripcion);
        var lubricante = await contexto.Articulos.SingleAsync(a => a.Descripcion == "Lubricante de cadena", Ct);
        // El siguiente libre después del mayor código que haya (en esta base puede haber otros de otras pruebas).
        Assert.True(lubricante.Codigo > 8101);
        Assert.Equal(["08100"], lubricante.CodigosAlternativos);

        // Al repetir, mantiene el número que se le dio.
        var repetido = await Importar(datos, new OpcionesMigracion());
        Assert.Equal(0, repetido.ArticulosNuevos);
    }

    [Fact]
    public async Task Con_tramos_no_copia_los_margenes()
    {
        await Importar(new DatosOrigen([A(9001, "Sin margen propio", margen: 80)], null), new OpcionesMigracion(UsarMargenesDeOrigen: false));

        await using var alcance = servicios.CreateAsyncScope();
        var articulo = await Contexto(alcance).Articulos.SingleAsync(a => a.Codigo == 9001, Ct);
        Assert.Null(articulo.MargenPublico);
        Assert.Null(articulo.MargenMayorista);
    }

    private async Task<InformeMigracion> Importar(DatosOrigen datos, OpcionesMigracion opciones)
    {
        await using var alcance = servicios.CreateAsyncScope();
        return await alcance.ServiceProvider.GetRequiredService<ServicioMigracion>().ImportarAsync(datos, opciones, Ct);
    }

    private static ErpDbContext Contexto(AsyncServiceScope alcance) => alcance.ServiceProvider.GetRequiredService<ErpDbContext>();
}
