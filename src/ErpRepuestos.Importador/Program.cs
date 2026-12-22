using ErpRepuestos.Importador;
using ErpRepuestos.Infrastructure;
using ErpRepuestos.Infrastructure.Auditoria;
using ErpRepuestos.Infrastructure.Migracion;
using Microsoft.Extensions.DependencyInjection;

// Uso:
//   ErpRepuestos.Importador --flexxus "<conexión Firebird>" --erp "<conexión PostgreSQL>" [--flexxus-compras "<conexión Firebird>"] [--tramos] [--aplicar]
// Sin --aplicar solo simula: muestra qué haría y no cambia nada.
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
          --aplicar  graba los cambios (sin esto, solo simula)
        """);
    return 1;
}

Console.WriteLine("Leyendo Flexxus...");
var origen = await new LectorFlexxus(opciones.Flexxus, opciones.Compras).LeerAsync();
Console.WriteLine($"  {origen.Articulos.Count} artículos, {origen.Clientes?.Count ?? 0} clientes, {origen.Proveedores?.Count ?? 0} proveedores, dólar {origen.CotizacionDolar}");

var servicios = new ServiceCollection();
servicios.AgregarInfraestructura(opciones.Erp);
servicios.AddScoped<IUsuarioActual, UsuarioMigracion>();
await using var proveedor = servicios.BuildServiceProvider();
await using var alcance = proveedor.CreateAsyncScope();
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

return 0;

sealed class UsuarioMigracion : IUsuarioActual
{
    public string Nombre => "migracion";
}

sealed record Argumentos(string Flexxus, string Erp, string? Compras, bool Tramos, bool Aplicar)
{
    public static Argumentos? Leer(string[] args)
    {
        string? flexxus = null, erp = null, compras = null;
        bool tramos = false, aplicar = false;
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--flexxus" when i + 1 < args.Length: flexxus = args[++i]; break;
                case "--erp" when i + 1 < args.Length: erp = args[++i]; break;
                case "--flexxus-compras" when i + 1 < args.Length: compras = args[++i]; break;
                case "--tramos": tramos = true; break;
                case "--aplicar": aplicar = true; break;
                default: return null;
            }
        }

        return flexxus is null || erp is null ? null : new Argumentos(flexxus, erp, compras, tramos, aplicar);
    }
}
