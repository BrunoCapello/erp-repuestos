using System.Text;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;
using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Infrastructure;
using ErpRepuestos.Infrastructure.Auditoria;
using ErpRepuestos.Infrastructure.Migracion;
using Microsoft.Extensions.DependencyInjection;

namespace ErpRepuestos.Tests;

/// <summary>La marca de muchos artículos juntos, por código.</summary>
public sealed class CargaMarcasPruebas(BaseDeDatosDePrueba bd) : PruebasConApi(bd)
{
    private readonly BaseDeDatosDePrueba bd = bd;

    [Fact]
    public async Task Muestra_los_cambios_crea_las_marcas_que_faltan_y_no_pisa_sin_tildar()
    {
        var sinMarca = await ArticuloAsync("Leva sin marca");
        var otro = await ArticuloAsync("Leva de fábrica");
        var conMarca = await ArticuloAsync("Leva con marca");
        await EnviarAsync<CargaMarcasDto>("/articulos/marcas", new CargarMarcasDto([new(conMarca.Codigo, "Leva Uno")]));

        var vm = new CargaMarcasViewModel(new ClienteApi(Admin));
        // El separador adentro de las comillas no corre las columnas, y la eñe llega bien aunque lo haya guardado Excel.
        await vm.CargarArchivoAsync(Encoding.Latin1.GetBytes(
            $"Descripcion;Codigo;Marca\r\n\"LEVA; 1\";{sinMarca.Codigo};Ñandú\r\nLEVA 2;{otro.Codigo};\r\nLEVA 3;{conMarca.Codigo};Leva Dos\r\nX;99999999;Ñandú\r\n"));
        Assert.Null(vm.Error);
        Assert.Equal([(conMarca.Codigo, "Leva Uno", "Leva Dos", false), (sinMarca.Codigo, null, "Ñandú", true)],
            vm.Revision.Select(f => (f.Dato.Codigo, f.Dato.MarcaActual, f.Dato.MarcaNueva, f.Marcado)));
        Assert.Contains("1 ya tiene otra marca", vm.TextoRevision);
        Assert.Contains("1 renglón sin marca", vm.TextoRevision);
        Assert.Contains("Se crean 2 marcas: Leva Dos, Ñandú", vm.TextoRevision);
        Assert.Contains("No existen: 99999999", vm.TextoRevision);
        Assert.DoesNotContain(await MarcasAsync(), m => m.Nombre == "Ñandú"); // revisar no cambia nada

        await vm.GuardarCommand.ExecuteAsync(null);
        Assert.Equal((null, "1 artículo con la marca nueva."), (vm.Error, vm.Mensaje));
        var marcas = await MarcasAsync();
        Assert.Equal(marcas.Single(m => m.Nombre == "Ñandú").Id, await MarcaDeAsync(sinMarca));
        Assert.Equal(marcas.Single(m => m.Nombre == "Leva Uno").Id, await MarcaDeAsync(conMarca));
        Assert.DoesNotContain(marcas, m => m.Nombre == "Leva Dos"); // no se tildó: tampoco se crea

        // Pegado sin títulos; la marca se reconoce sin importar las mayúsculas, y si estaba dada de baja vuelve.
        await Admin.PostAsync($"/marcas/{marcas.Single(m => m.Nombre == "Ñandú").Id}/baja", null, Ct);
        vm.Texto = $"{sinMarca.Codigo}\tñandú\n{otro.Codigo}\tñandú";
        await vm.RevisarCommand.ExecuteAsync(null);
        Assert.Equal("Ñandú", Assert.Single(vm.Revision).Dato.MarcaNueva);
        Assert.Contains("1 ya tenía esa marca.", vm.TextoRevision);
        await vm.GuardarCommand.ExecuteAsync(null);
        Assert.Equal((await MarcasAsync()).Single(m => m.Nombre == "Ñandú").Id, await MarcaDeAsync(otro));

        await RechazaAsync("/articulos/marcas", new CargarMarcasDto([new(otro.Codigo, "Una"), new(otro.Codigo, "Otra")]), "dos veces");

        Task<List<ClasificacionDto>> MarcasAsync() => LeerAsync<List<ClasificacionDto>>("/marcas");
        async Task<Guid?> MarcaDeAsync(ArticuloDto a) => (await LeerAsync<ArticuloDto>($"/articulos/{a.Id}")).MarcaId;
    }

    [Fact]
    public async Task Volver_a_importar_del_sistema_anterior_no_borra_la_marca_cargada()
    {
        var coleccion = new ServiceCollection();
        coleccion.AgregarInfraestructura(bd.CadenaConexion);
        coleccion.AddScoped<IUsuarioActual, UsuarioSistema>();
        await using var servicios = coleccion.BuildServiceProvider();
        async Task<InformeMigracion> ImportarAsync(string marca)
        {
            await using var alcance = servicios.CreateAsyncScope();
            return await alcance.ServiceProvider.GetRequiredService<ServicioMigracion>().ImportarAsync(
                new DatosOrigen([new ArticuloOrigen("880022", "Importado", "FRENOS", marca, Moneda.Pesos, 100, 50, 25, true, true, 0, 0, null, 40)], null),
                new OpcionesMigracion(true, Simular: false), Ct);
        }

        await ImportarAsync("ALTERNATIVA");
        var cambio = Assert.Single((await EnviarAsync<CargaMarcasDto>("/articulos/marcas", new CargarMarcasDto([new("880022", "Freno Uno")]))).Cambios);
        Assert.Null(cambio.MarcaActual); // la del sistema anterior para los que no tenían no cuenta como marca
        Assert.Contains((await ImportarAsync("ALTERNATIVA")).Avisos, a => a.Contains("conservan la de acá", StringComparison.Ordinal));
        Assert.Equal("Freno Uno", await MarcaAsync());

        await ImportarAsync("FRENO DOS"); // si el sistema anterior tiene una de verdad, manda esa
        Assert.Equal("FRENO DOS", await MarcaAsync());

        async Task<string> MarcaAsync()
        {
            var id = (await LeerAsync<ArticuloDto>("/articulos/codigo/880022")).MarcaId;
            return (await LeerAsync<List<ClasificacionDto>>("/marcas")).Single(m => m.Id == id).Nombre;
        }
    }
}
