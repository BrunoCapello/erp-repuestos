using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;
using ErpRepuestos.Domain.Seguridad;

namespace ErpRepuestos.Tests;

/// <summary>La pantalla de usuarios del cliente contra la API real (base de prueba).</summary>
public sealed class PantallaUsuariosPruebas(BaseDeDatosDePrueba bd) : IClassFixture<BaseDeDatosDePrueba>, IAsyncLifetime
{
    private ApiDePrueba api = null!;
    private UsuariosViewModel vm = null!;

    public async ValueTask InitializeAsync()
    {
        api = new ApiDePrueba(bd.CadenaConexion);
        vm = new UsuariosViewModel(new ClienteApi(await api.ComoAdminAsync()));
        await vm.ActualizarAsync();
    }

    public async ValueTask DisposeAsync() => await api.DisposeAsync();

    [Fact]
    public void Al_abrir_carga_usuarios_y_roles()
    {
        Assert.Null(vm.Error);
        Assert.Contains(vm.Items, u => u.Usuario == "admin");
        Assert.Equal([RolesPredefinidos.Administrador, RolesPredefinidos.Consulta, RolesPredefinidos.Vendedor], vm.Roles.Order());
    }

    [Fact]
    public async Task Alta_baja_y_reactivacion_desde_la_pantalla()
    {
        vm.NuevoCommand.Execute(null);
        Assert.True(vm.Editando);
        Assert.Equal(RolesPredefinidos.Vendedor, vm.Rol);
        vm.Usuario = "mostrador";
        vm.NombreCompleto = "Mostrador";
        vm.ClaveInicial = "1045";
        vm.TopeDescuento = 15;

        await vm.GuardarCommand.ExecuteAsync(null);

        Assert.Null(vm.Error);
        Assert.False(vm.Editando);
        Assert.Equal("mostrador", vm.Seleccionado?.Usuario);
        Assert.Equal(15, vm.Seleccionado?.TopeDescuento);

        vm.EliminarCommand.Execute(null);
        Assert.True(vm.Confirmando);
        await vm.ConfirmarCommand.ExecuteAsync(null);
        Assert.False(vm.Confirmando);
        Assert.DoesNotContain(vm.Items, u => u.Usuario == "mostrador");

        vm.MostrarInactivos = true;
        vm.Seleccionado = vm.Items.Single(u => u.Usuario == "mostrador");
        Assert.True(vm.ReactivarCommand.CanExecute(null));
        await vm.ReactivarCommand.ExecuteAsync(null);
        Assert.True(vm.Seleccionado?.Activo);
    }

    [Fact]
    public async Task Editar_y_resetear_clave()
    {
        await CrearAsync("caja", "Caja");
        vm.NombreCompleto = "Caja principal";
        vm.Rol = RolesPredefinidos.Consulta;
        await vm.GuardarCommand.ExecuteAsync(null);

        Assert.Equal("Caja principal", vm.Seleccionado?.NombreCompleto);
        Assert.Equal(RolesPredefinidos.Consulta, vm.Seleccionado?.Rol);

        vm.ClaveReseteo = "9876";
        await vm.ResetearClaveCommand.ExecuteAsync(null);
        Assert.Null(vm.Error);
        Assert.Equal("", vm.ClaveReseteo);
        Assert.True(vm.Seleccionado?.DebeCambiarClave);
        await api.ComoAsync("caja", "9876");
    }

    [Fact]
    public async Task Un_usuario_repetido_muestra_el_error_del_servidor_y_sigue_editando()
    {
        vm.NuevoCommand.Execute(null);
        vm.Usuario = "admin";
        vm.NombreCompleto = "Otro";
        vm.ClaveInicial = "1234";

        await vm.GuardarCommand.ExecuteAsync(null);

        Assert.Contains("Ya existe el usuario", vm.Error);
        Assert.True(vm.Editando);
    }

    [Fact]
    public async Task Sin_clave_inicial_no_llama_al_servidor()
    {
        var cantidad = vm.Items.Count;
        vm.NuevoCommand.Execute(null);
        vm.Usuario = "sinclave";
        vm.NombreCompleto = "Sin clave";

        await vm.GuardarCommand.ExecuteAsync(null);

        Assert.StartsWith("Indicá una clave inicial", vm.Error);
        vm.CancelarCommand.Execute(null);
        Assert.False(vm.Editando);
        Assert.Equal(cantidad, vm.Items.Count);
    }

    [Fact]
    public void Mientras_se_edita_no_se_puede_dar_de_baja_ni_crear_otro()
    {
        vm.Seleccionado = vm.Items.First();
        Assert.True(vm.Habilitada); // sin tocar ningún "editar"
        Assert.False(vm.GuardarCommand.CanExecute(null));
        Assert.True(vm.EliminarCommand.CanExecute(null));
        var nombre = vm.NombreCompleto;

        vm.NombreCompleto = nombre + " y algo";
        Assert.False(vm.NuevoCommand.CanExecute(null));
        Assert.False(vm.EliminarCommand.CanExecute(null));
        Assert.True(vm.GuardarCommand.CanExecute(null));
        Assert.False(vm.SinCambios);

        // Si vuelve a quedar como estaba, no hay nada que guardar.
        vm.NombreCompleto = nombre;
        Assert.True(vm.SinCambios);
        Assert.False(vm.GuardarCommand.CanExecute(null));
    }

    private async Task CrearAsync(string usuario, string nombre)
    {
        vm.NuevoCommand.Execute(null);
        vm.Usuario = usuario;
        vm.NombreCompleto = nombre;
        vm.ClaveInicial = "1111";
        await vm.GuardarCommand.ExecuteAsync(null);
        Assert.Null(vm.Error);
    }
}
