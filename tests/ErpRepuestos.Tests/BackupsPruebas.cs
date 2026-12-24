using System.Text;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;
using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Domain.Configuracion;
using ErpRepuestos.Infrastructure.Backups;
using Npgsql;

namespace ErpRepuestos.Tests;

/// <summary>Copias cifradas de la base: se hacen, se restauran de verdad y se ordenan solas.</summary>
public sealed class BackupsPruebas(BaseDeDatosDePrueba bd) : PruebasConApi(bd), IDisposable
{
    private readonly BaseDeDatosDePrueba bd = bd;
    private readonly string raiz = Directory.CreateTempSubdirectory("erp-backups-").FullName;

    public void Dispose() => Directory.Delete(raiz, recursive: true);

    [Fact]
    public async Task Se_hace_se_guarda_en_dos_carpetas_y_se_restaura_en_otra_base()
    {
        var articulo = await ArticuloAsync("Artículo del backup");
        var (carpeta, segunda) = (Path.Combine(raiz, "uno"), Path.Combine(raiz, "dos"));
        await RechazaAsync("/configuracion/backups", new GuardarBackupsDto("relativa", null, new(13, 0), 30, "clave larga"), "completa", put: true);
        await RechazaAsync("/configuracion/backups", new GuardarBackupsDto(carpeta, carpeta, new(13, 0), 30, "clave larga"), "otra", put: true);

        var vm = new BackupsViewModel(new ClienteApi(Admin)) { Consulta = TimeSpan.FromMilliseconds(50) };
        await vm.IniciarAsync();
        Assert.Equal(("13:00", "30", false), (vm.Hora, vm.Dias, vm.HacerAhoraCommand.CanExecute(null)));
        Assert.Contains(await LeerAsync<List<AvisoInicioDto>>("/inicio"), a => a.Clave == "Backup" && a.Fecha is null);
        (vm.Carpeta, vm.SegundaCarpeta, vm.Hora, vm.Clave, vm.RepetirClave) = (carpeta, segunda, "930", "corta", "corta");
        await vm.GuardarCommand.ExecuteAsync(null);
        Assert.Contains("8 caracteres", vm.Error);
        (vm.Clave, vm.RepetirClave) = ("clave larga", "clave larga");
        await vm.GuardarCommand.ExecuteAsync(null);
        Assert.Null(vm.Error);
        Assert.Equal(("09:30", ""), (vm.Hora, vm.Clave));

        // Uno viejo de esta base se borra; lo que no es nuestro, no.
        var nombre = new NpgsqlConnectionStringBuilder(bd.CadenaConexion).Database;
        await File.WriteAllTextAsync(Path.Combine(carpeta, $"{nombre}-2020-01-01-130000.erpbak"), "", Ct);
        await File.WriteAllTextAsync(Path.Combine(carpeta, "otra-2020-01-01-130000.erpbak"), "", Ct);
        await vm.HacerAhoraCommand.ExecuteAsync(null);
        Assert.Null(vm.Error);
        Assert.Equal(("Backup hecho.", false), (vm.Mensaje, vm.ConProblema));
        var archivo = Assert.Single(vm.Backups).Archivo;
        Assert.Equal(2, Directory.GetFiles(carpeta).Length);
        Assert.Equal(archivo, Path.GetFileName(Assert.Single(Directory.GetFiles(segunda))));
        Assert.DoesNotContain(await LeerAsync<List<AvisoInicioDto>>("/inicio"), a => a.Clave == "Backup");

        var ruta = Path.Combine(carpeta, archivo);
        var otra = new NpgsqlConnectionStringBuilder(bd.CadenaConexion) { Database = nombre + "_r", Pooling = false }.ConnectionString;
        Assert.Contains("clave", (await Assert.ThrowsAsync<InvalidDataException>(() => ServicioBackups.RestaurarAsync(ruta, "otra clave", otra, Ct))).Message);
        Assert.Contains("ya tiene datos", (await Assert.ThrowsAsync<InvalidOperationException>(() => ServicioBackups.RestaurarAsync(ruta, "clave larga", bd.CadenaConexion, Ct))).Message);
        await ServicioBackups.RestaurarAsync(ruta, "clave larga", otra, Ct);
        try
        {
            // La copia anda: la API arranca con ella y está el artículo.
            await using var api = new ApiDePrueba(otra);
            Assert.Equal("Artículo del backup", (await LeerAsync<ArticuloDto>($"/articulos/{articulo.Id}", await api.ComoAdminAsync())).Descripcion);
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            await using var conexion = new NpgsqlConnection(bd.CadenaConexion);
            await conexion.OpenAsync(Ct);
            await using var borrar = new NpgsqlCommand($"DROP DATABASE \"{nombre}_r\" WITH (FORCE)", conexion);
            await borrar.ExecuteNonQueryAsync(Ct);
        }

        // Si falta la segunda carpeta, el backup vale igual pero se avisa.
        Directory.Delete(segunda, recursive: true);
        await File.WriteAllTextAsync(segunda, "ya no es una carpeta", Ct);
        await vm.HacerAhoraCommand.ExecuteAsync(null);
        Assert.True(vm.ConProblema);
        Assert.Contains("segunda carpeta", vm.Estado);
        Assert.Contains(await LeerAsync<List<AvisoInicioDto>>("/inicio"), a => a.Clave == "Backup" && a.Fecha is not null);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    [InlineData(1024 * 1024)]
    [InlineData(2 * 1024 * 1024 + 7)]
    public async Task Lo_cifrado_vuelve_igual_y_se_nota_si_lo_tocaron(int largo)
    {
        var datos = new byte[largo];
        new Random(1).NextBytes(datos);
        var sal = new byte[CifradoBackups.LargoSal];
        using var cifrado = new MemoryStream();
        await CifradoBackups.CifrarAsync(new MemoryStream(datos), cifrado, CifradoBackups.Derivar("una clave", sal), sal, Ct);
        var bytes = cifrado.ToArray();
        using var vuelta = new MemoryStream();
        await CifradoBackups.DescifrarAsync(new MemoryStream(bytes), vuelta, "una clave", Ct);
        Assert.Equal(datos, vuelta.ToArray());

        Task Abrir(byte[] b) => CifradoBackups.DescifrarAsync(new MemoryStream(b), new MemoryStream(), "una clave", Ct);
        await Assert.ThrowsAsync<InvalidDataException>(() => Abrir(bytes[..^1]));
        await Assert.ThrowsAsync<InvalidDataException>(() => Abrir(Encoding.UTF8.GetBytes("esto no es un backup, es un texto cualquiera")));
        bytes[^1] ^= 1;
        await Assert.ThrowsAsync<InvalidDataException>(() => Abrir(bytes));
        if (largo > 1024 * 1024)
        {
            // Sin el último pedazo: lo que queda es válido, pero falta el final.
            await Assert.ThrowsAsync<InvalidDataException>(() => Abrir(bytes[..(32 + 21 + 1024 * 1024)]));
        }
    }

    [Theory]
    [InlineData("2026-03-10T12:59", "2026-03-09T13:01", null, false)] // todavía no es la hora
    [InlineData("2026-03-10T13:00", "2026-03-09T13:01", null, true)]
    [InlineData("2026-03-10T18:00", "2026-03-10T13:00", null, false)] // ya se hizo
    [InlineData("2026-03-10T09:00", "2026-03-08T13:00", null, true)] // ayer la PC estaba apagada
    [InlineData("2026-03-10T09:00", null, null, true)] // recién configurado
    [InlineData("2026-03-10T13:30", "2026-03-09T13:01", "2026-03-10T13:00", false)] // falló hace poco
    [InlineData("2026-03-10T14:01", "2026-03-09T13:01", "2026-03-10T13:00", true)] // vuelve a probar
    public void Corresponde_una_vez_por_dia(string ahora, string? ultimo, string? fallo, bool corresponde)
    {
        static DateTimeOffset Local(string fecha) => new(DateTime.Parse(fecha), TimeSpan.FromHours(-3));
        var config = new ConfiguracionBackups
        {
            Llave = [1], Hora = new(13, 0), UltimoCorrecto = ultimo is null ? null : Local(ultimo).ToUniversalTime(),
            UltimoIntento = fallo is null ? null : Local(fallo).ToUniversalTime(), UltimoError = fallo is null ? null : "No anduvo",
        };
        Assert.Equal(corresponde, config.Corresponde(Local(ahora), TimeSpan.FromHours(1)));
        config.Llave = [];
        Assert.False(config.Corresponde(Local(ahora), TimeSpan.FromHours(1)));
    }
}
