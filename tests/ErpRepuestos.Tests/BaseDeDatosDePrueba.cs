using Npgsql;

namespace ErpRepuestos.Tests;

/// <summary>
/// Crea una base PostgreSQL vacía para cada clase de pruebas y la borra al terminar.
/// El servidor se toma de la variable ERP_TEST_DB (por defecto, el Postgres local de desarrollo).
/// </summary>
public sealed class BaseDeDatosDePrueba : IAsyncLifetime
{
    private static readonly string Servidor =
        Environment.GetEnvironmentVariable("ERP_TEST_DB")
        ?? "Host=localhost;Port=5432;Username=erp;Password=erp;Database=postgres";

    private readonly string nombre = $"erp_test_{Guid.NewGuid():N}";

    public string CadenaConexion => new NpgsqlConnectionStringBuilder(Servidor) { Database = nombre }.ConnectionString;

    public async ValueTask InitializeAsync()
    {
        await using var conexion = new NpgsqlConnection(Servidor);
        await conexion.OpenAsync();
        await using var comando = new NpgsqlCommand($"CREATE DATABASE {nombre}", conexion);
        await comando.ExecuteNonQueryAsync();
    }

    public async ValueTask DisposeAsync()
    {
        NpgsqlConnection.ClearAllPools();
        await using var conexion = new NpgsqlConnection(Servidor);
        await conexion.OpenAsync();
        await using var comando = new NpgsqlCommand($"DROP DATABASE IF EXISTS {nombre} WITH (FORCE)", conexion);
        await comando.ExecuteNonQueryAsync();
    }
}
