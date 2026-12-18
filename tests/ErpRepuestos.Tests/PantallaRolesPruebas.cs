using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;
using ErpRepuestos.Domain.Seguridad;

namespace ErpRepuestos.Tests;

/// <summary>La pantalla de roles del cliente contra la API real (base de prueba).</summary>
public sealed class PantallaRolesPruebas(BaseDeDatosDePrueba bd) : IClassFixture<BaseDeDatosDePrueba>, IAsyncLifetime
{
    private ApiDePrueba api = null!;
    private RolesViewModel vm = null!;

    public async ValueTask InitializeAsync()
    {
        api = new ApiDePrueba(bd.CadenaConexion);
        vm = new RolesViewModel(new ClienteApi(await api.ComoAdminAsync()));
        await vm.ActualizarAsync();
    }

    public async ValueTask DisposeAsync() => await api.DisposeAsync();

    [Fact]
    public void Al_abrir_muestra_los_permisos_agrupados_por_modulo()
    {
        Assert.Null(vm.Error);
        Assert.Equal(["Ventas", "Clientes", "Stock", "Compras", "Bancos y cheques", "Configuración"],
            vm.Grupos.Select(g => g.Modulo));
        Assert.Contains(vm.Roles, r => r.Nombre == RolesPredefinidos.Vendedor);
    }

    [Fact]
    public void El_administrador_no_se_edita_ni_se_borra()
    {
        vm.Seleccionado = vm.Roles.Single(r => r.Nombre == RolesPredefinidos.Administrador);

        Assert.True(vm.EsProtegido);
        Assert.False(vm.EditarCommand.CanExecute(null));
        Assert.False(vm.BorrarCommand.CanExecute(null));
        Assert.All(vm.Grupos.SelectMany(g => g.Permisos), p => Assert.True(p.Marcado));
    }

    [Fact]
    public async Task Crear_editar_y_borrar_un_rol_desde_la_pantalla()
    {
        vm.NuevoCommand.Execute(null);
        vm.Nombre = "Mostrador";
        Marcar(Permisos.VentasConsultar, Permisos.PresupuestosCrear);
        await vm.GuardarCommand.ExecuteAsync(null);

        Assert.Null(vm.Error);
        Assert.Equal("Mostrador", vm.Seleccionado?.Nombre);
        Assert.Equal([Permisos.VentasConsultar, Permisos.PresupuestosCrear], vm.Seleccionado?.Permisos);

        vm.EditarCommand.Execute(null);
        Marcar(Permisos.FacturasCrear);
        await vm.GuardarCommand.ExecuteAsync(null);
        Assert.Contains(Permisos.FacturasCrear, vm.Seleccionado!.Permisos);

        vm.BorrarCommand.Execute(null);
        Assert.True(vm.ConfirmandoBorrado);
        await vm.ConfirmarBorradoCommand.ExecuteAsync(null);

        Assert.Null(vm.Error);
        Assert.DoesNotContain(vm.Roles, r => r.Nombre == "Mostrador");
    }

    [Fact]
    public async Task Sin_permisos_marcados_no_guarda()
    {
        vm.NuevoCommand.Execute(null);
        vm.Nombre = "Vacío";

        await vm.GuardarCommand.ExecuteAsync(null);

        Assert.Equal("Marcá al menos un permiso.", vm.Error);
        Assert.True(vm.Editando);
    }

    [Fact]
    public async Task Borrar_un_rol_con_usuarios_muestra_el_motivo()
    {
        vm.Seleccionado = vm.Roles.Single(r => r.Nombre == RolesPredefinidos.Vendedor);
        var http = await api.ComoAdminAsync();
        await http.PostAsync("/usuarios", System.Net.Http.Json.JsonContent.Create(
            new { usuario = "vend1", nombreCompleto = "Vendedor", rol = RolesPredefinidos.Vendedor, claveInicial = "1234" }),
            TestContext.Current.CancellationToken);

        vm.BorrarCommand.Execute(null);
        await vm.ConfirmarBorradoCommand.ExecuteAsync(null);

        Assert.Contains("usuario(s) asignado(s)", vm.Error);
        Assert.Contains(vm.Roles, r => r.Nombre == RolesPredefinidos.Vendedor);
    }

    private void Marcar(params string[] codigos)
    {
        foreach (var p in vm.Grupos.SelectMany(g => g.Permisos).Where(p => codigos.Contains(p.Codigo)))
        {
            p.Marcado = true;
        }
    }
}
