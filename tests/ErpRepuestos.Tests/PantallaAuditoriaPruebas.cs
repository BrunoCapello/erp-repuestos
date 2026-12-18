using System.Net.Http.Json;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Domain.Seguridad;

namespace ErpRepuestos.Tests;

/// <summary>El visor de auditoría del cliente contra la API real (base de prueba).</summary>
public sealed class PantallaAuditoriaPruebas(BaseDeDatosDePrueba bd) : IClassFixture<BaseDeDatosDePrueba>, IAsyncLifetime
{
    private ApiDePrueba api = null!;
    private HttpClient admin = null!;
    private AuditoriaViewModel vm = null!;

    public async ValueTask InitializeAsync()
    {
        api = new ApiDePrueba(bd.CadenaConexion);
        admin = await api.ComoAdminAsync();
        await admin.PostAsJsonAsync("/usuarios",
            new CrearUsuarioDto("pedro", "Pedro", RolesPredefinidos.Vendedor, "1234", null),
            TestContext.Current.CancellationToken);
        vm = new AuditoriaViewModel(new ClienteApi(admin));
        await vm.IniciarAsync();
    }

    public async ValueTask DisposeAsync() => await api.DisposeAsync();

    [Fact]
    public void Al_abrir_muestra_la_ultima_semana_y_selecciona_lo_mas_nuevo()
    {
        Assert.Null(vm.Error);
        Assert.Equal(DateTime.Today.AddDays(-7), vm.Desde);
        Assert.NotEmpty(vm.Registros);
        Assert.Same(vm.Registros[0], vm.Seleccionado);
        Assert.Contains("admin", vm.Usuarios);
    }

    [Fact]
    public async Task Filtrar_por_accion_trae_solo_esa_accion()
    {
        vm.Accion = vm.Acciones.Single(a => a.Valor == "Alta");
        vm.Entidad = vm.Entidades.Single(e => e.Valor == "Usuario");

        await vm.BuscarCommand.ExecuteAsync(null);

        Assert.All(vm.Registros, r => Assert.Equal("Alta", r.AccionTexto));
        Assert.Contains(vm.Registros, r => r.Registro == "pedro");
    }

    [Fact]
    public async Task Hasta_hoy_incluye_lo_de_hoy_y_hasta_ayer_no()
    {
        vm.Hasta = DateTime.Today;
        await vm.BuscarCommand.ExecuteAsync(null);
        Assert.NotEmpty(vm.Registros);

        vm.Hasta = DateTime.Today.AddDays(-1);
        await vm.BuscarCommand.ExecuteAsync(null);
        Assert.Empty(vm.Registros);
        Assert.Equal("Sin resultados", vm.TextoPagina);
    }

    [Fact]
    public async Task Limpiar_filtros_vuelve_a_todo()
    {
        vm.Usuario = "admin";
        vm.Accion = vm.Acciones.Single(a => a.Valor == "Baja");

        await vm.LimpiarFiltrosCommand.ExecuteAsync(null);

        Assert.Null(vm.Desde);
        Assert.Equal("Todas", vm.Accion.Texto);
        Assert.NotEmpty(vm.Registros);
        Assert.False(vm.AnteriorCommand.CanExecute(null));
    }
}
