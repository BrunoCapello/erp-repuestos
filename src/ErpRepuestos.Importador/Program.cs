using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Importador;
using ErpRepuestos.Infrastructure;
using ErpRepuestos.Infrastructure.Auditoria;
using ErpRepuestos.Infrastructure.Migracion;
using Microsoft.Extensions.DependencyInjection;

// Uso:
//   ErpRepuestos.Importador --flexxus "<conexión Firebird>" --erp "<conexión PostgreSQL>" [--flexxus-compras "<conexión Firebird>"] [--tramos] [--aplicar]
// Sin --aplicar solo simula: muestra qué haría y no cambia nada.
//   ErpRepuestos.Importador --fotos "<carpeta>" --erp "<conexión PostgreSQL>" [--flexxus "<conexión Firebird>"] [--por-nombre] [--aplicar]
// Con --fotos carga solo las fotos: no toca artículos, clientes ni stock.
//   ErpRepuestos.Importador --solo-bancos --flexxus "<conexión Firebird>" --erp "<conexión PostgreSQL>" [--aplicar]
// Con --solo-bancos agrega los bancos, las sucursales y las cuentas propias que falten: no toca nada más. En la importación completa también van.
// Con --tramos no se copian los márgenes de cada artículo (los precios salen de la tabla por tramos).

var opciones = Argumentos.Leer(args);
if (opciones is null)
{
    Console.Error.WriteLine("""
        Uso: ErpRepuestos.Importador --flexxus "<conexión Firebird>" --erp "<conexión PostgreSQL>" [--flexxus-compras "<conexión Firebird>"] [--tramos] [--aplicar]
          --flexxus  ej. "DataSource=localhost;Port=3050;Database=/firebird/data/DB-GBCMOTOS.gdb;User=SYSDBA;Password=masterkey;Charset=WIN1252"
          --erp      ej. "Host=localhost;Port=5433;Database=erp;Username=erp;Password=erp"
          --flexxus-compras  la segunda base (DB-MLT...), para que el último ingreso de cada artículo cuente también esas compras
          --tramos   no copia el margen de cada artículo: los precios salen de la tabla por tramos
          --solo-bancos  agrega únicamente los bancos, las sucursales y las cuentas propias que falten: no toca artículos, clientes ni stock
          --aplicar  graba los cambios (sin esto, solo simula)

        Solo las fotos: ErpRepuestos.Importador --fotos "<carpeta>" --erp "<conexión PostgreSQL>" [--flexxus "<conexión Firebird>"] [--por-nombre] [--aplicar]
          --fotos       la carpeta, de esta PC o de la red (ej. "C:\Fotos")
          --flexxus     usa las fotos que cada artículo tiene enlazadas
          --por-nombre  usa también los archivos cuyo nombre empieza con el código del artículo (ej. "2832 Bujia.jpg")
        """);
    return 1;
}

var servicios = new ServiceCollection();
servicios.AgregarInfraestructura(opciones.Erp);
servicios.AddScoped<IUsuarioActual, UsuarioMigracion>();
await using var proveedor = servicios.BuildServiceProvider();
await using var alcance = proveedor.CreateAsyncScope();
if (opciones.Fotos is not null)
{
    return await ImportarFotosAsync(opciones, alcance.ServiceProvider.GetRequiredService<ServicioMigracionFotos>());
}

Console.WriteLine("Leyendo Flexxus...");
var lector = new LectorFlexxus(opciones.Flexxus!, opciones.Compras);
if (opciones.SoloBancos)
{
    Console.WriteLine(opciones.Aplicar ? "Bancos cargados:" : "SIMULACIÓN (no se grabó nada; usá --aplicar para grabar):");
    await ImportarBancosAsync();
    return 0;
}

var origen = await lector.LeerAsync();
Console.WriteLine($"  {origen.Articulos.Count} artículos, {origen.Clientes?.Count ?? 0} clientes, {origen.Proveedores?.Count ?? 0} proveedores, dólar {origen.CotizacionDolar}");

var informe = await alcance.ServiceProvider.GetRequiredService<ServicioMigracion>()
    .ImportarAsync(origen, new OpcionesMigracion(!opciones.Tramos, Simular: !opciones.Aplicar));

Console.WriteLine(informe.Simulado ? "SIMULACIÓN (no se grabó nada; usá --aplicar para grabar):" : "Importación grabada:");
Console.WriteLine($"  Artículos nuevos: {informe.ArticulosNuevos}, actualizados: {informe.ArticulosActualizados}, sin cambios: {informe.ArticulosSinCambios}");
Console.WriteLine($"  Rubros nuevos: {informe.RubrosNuevos}, marcas nuevas: {informe.MarcasNuevas}");
Console.WriteLine($"  Clientes nuevos: {informe.ClientesNuevos}, actualizados: {informe.ClientesActualizados}, sin cambios: {informe.ClientesSinCambios}");
Console.WriteLine($"  Proveedores nuevos: {informe.ProveedoresNuevos}, actualizados: {informe.ProveedoresActualizados}, sin cambios: {informe.ProveedoresSinCambios}");
Console.WriteLine($"  Proveedores de artículos nuevos: {informe.VinculosNuevos}, actualizados: {informe.VinculosActualizados}, sin cambios: {informe.VinculosSinCambios}");
Console.WriteLine($"  Ajustes de stock: {informe.AjustesDeStock}, cotización cargada: {(informe.CotizacionCargada ? "sí" : "no (ya había)")}");
foreach (var aviso in informe.Avisos)
{
    Console.WriteLine($"  Aviso: {aviso}");
}

await ImportarBancosAsync();
return 0;

async Task ImportarBancosAsync()
{
    var bancos = await alcance.ServiceProvider.GetRequiredService<ServicioMigracionBancos>().ImportarAsync(await lector.LeerBancosAsync(), simular: !opciones.Aplicar);
    Console.WriteLine($"  Bancos nuevos: {bancos.BancosNuevos}, ya cargados: {bancos.BancosYaCargados}");
    Console.WriteLine($"  Sucursales nuevas: {bancos.SucursalesNuevas}, ya cargadas: {bancos.SucursalesYaCargadas}");
    Console.WriteLine($"  Cuentas propias nuevas: {bancos.CuentasNuevas}, ya cargadas: {bancos.CuentasYaCargadas}");
    foreach (var aviso in bancos.Avisos)
    {
        Console.WriteLine($"  Aviso: {aviso}");
    }
}

static async Task<int> ImportarFotosAsync(Argumentos opciones, ServicioMigracionFotos servicio)
{
    if (!Directory.Exists(opciones.Fotos))
    {
        Console.Error.WriteLine($"No encuentro la carpeta {opciones.Fotos}");
        return 1;
    }

    var enlazadas = opciones.Flexxus is null ? [] : await new LectorFlexxus(opciones.Flexxus).LeerFotosAsync();
    Console.WriteLine($"Buscando fotos en {opciones.Fotos}...");
    var informe = await servicio.ImportarAsync(opciones.Fotos, enlazadas, new OpcionesFotos(opciones.PorNombre, Simular: !opciones.Aplicar), Fotos.Preparar,
        (van, son) =>
        {
            if (van % 50 == 0 || van == son)
            {
                Console.WriteLine($"  {van} de {son}");
            }
        });

    Console.WriteLine(informe.Simulado ? "SIMULACIÓN (no se grabó nada; usá --aplicar para grabar):" : "Fotos cargadas:");
    Console.WriteLine($"  Imágenes en la carpeta: {informe.Archivos}");
    Console.WriteLine($"  Fotos para cargar: {informe.Elegidas.Count} ({informe.Elegidas.Count(e => e.Enlazada)} enlazadas en Flexxus, {informe.Elegidas.Count(e => !e.Enlazada)} por el nombre)");
    Console.WriteLine($"  Artículos que ya tenían foto (no se tocan): {informe.YaTenian}");
    Console.WriteLine($"  Enlazadas en Flexxus, sin el archivo en la carpeta: {informe.NoEncontradas.Count}");
    foreach (var f in informe.NoEncontradas)
    {
        Console.WriteLine($"    {f.Codigo}: {f.Ruta}");
    }

    foreach (var f in informe.Fallidas)
    {
        Console.WriteLine($"  Aviso: no se pudo leer {f.Archivo} (artículo {f.Codigo})");
    }

    // Para revisarlas en Excel antes de grabar.
    const string lista = "fotos-importadas.csv";
    string Celda(string texto) => $"\"{texto.Replace("\"", "\"\"")}\"";
    await File.WriteAllLinesAsync(lista, ["Código;Descripción;Cómo;Archivo", .. informe.Elegidas.Select(e =>
        string.Join(';', Celda(e.Codigo), Celda(e.Descripcion), e.Enlazada ? "Flexxus" : "Nombre", Celda(e.Archivo)))], new System.Text.UTF8Encoding(true));
    Console.WriteLine($"  El detalle quedó en {Path.GetFullPath(lista)}");
    return 0;
}

sealed class UsuarioMigracion : IUsuarioActual
{
    public string Nombre => "migracion";
}

sealed record Argumentos(string? Flexxus, string Erp, string? Compras, bool Tramos, bool Aplicar, string? Fotos, bool PorNombre, bool SoloBancos)
{
    public static Argumentos? Leer(string[] args)
    {
        string? flexxus = null, erp = null, compras = null, fotos = null;
        bool tramos = false, aplicar = false, porNombre = false, soloBancos = false;
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--flexxus" when i + 1 < args.Length: flexxus = args[++i]; break;
                case "--erp" when i + 1 < args.Length: erp = args[++i]; break;
                case "--flexxus-compras" when i + 1 < args.Length: compras = args[++i]; break;
                case "--fotos" when i + 1 < args.Length: fotos = args[++i]; break;
                case "--por-nombre": porNombre = true; break;
                case "--solo-bancos": soloBancos = true; break;
                case "--tramos": tramos = true; break;
                case "--aplicar": aplicar = true; break;
                default: return null;
            }
        }

        // Para las fotos alcanza con Flexxus o con los nombres; para lo demás, Flexxus es obligatorio.
        var faltaOrigen = flexxus is null && !(fotos is not null && porNombre);
        return faltaOrigen || erp is null ? null : new Argumentos(flexxus, erp, compras, tramos, aplicar, fotos, porNombre, soloBancos);
    }
}
