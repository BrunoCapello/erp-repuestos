using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;
using ErpRepuestos.Domain.Seguridad;

namespace ErpRepuestos.Tests;

public sealed class VentanaPrincipalPruebas
{
    private static readonly Sesion Admin = new(
        "admin", "Administrador", false, [RolesPredefinidos.Administrador], Permisos.Todos);
    [Fact]
    public void Abrir_una_pantalla_ya_abierta_no_duplica_la_pestana()
    {
        var vm = new VentanaPrincipalViewModel(Admin);

        vm.AbrirCommand.Execute("Clientes");
        vm.AbrirCommand.Execute("Artículos");
        vm.AbrirCommand.Execute("Clientes");

        Assert.Equal(["Inicio", "Clientes", "Artículos"], vm.Pestanas.Select(p => p.Titulo));
        Assert.Equal("Clientes", vm.PestanaSeleccionada?.Titulo);
    }

    [Fact]
    public void La_pestana_de_inicio_no_se_cierra()
    {
        var vm = new VentanaPrincipalViewModel(Admin);

        vm.CerrarCommand.Execute(vm.Pestanas[0]);

        Assert.Single(vm.Pestanas);
    }

    [Fact]
    public void El_rol_consulta_solo_ve_ventas_listados_y_maestros()
    {
        var consulta = new Sesion("gris", "Consulta", false, [RolesPredefinidos.Consulta],
            RolesPredefinidos.PermisosIniciales[RolesPredefinidos.Consulta]);

        var vm = new VentanaPrincipalViewModel(consulta);

        Assert.True(vm.VerVentas);
        Assert.True(vm.VerMaestros);
        Assert.False(vm.VerAjustesStock);
        Assert.False(vm.VerAdministracion);
        Assert.False(vm.VerConfiguracion);
    }

    [Fact]
    public void Cerrar_sesion_avisa_a_la_aplicacion()
    {
        var vm = new VentanaPrincipalViewModel(Admin);
        var cerrada = false;
        vm.SesionCerrada += () => cerrada = true;

        vm.CerrarSesionCommand.Execute(null);

        Assert.True(cerrada);
    }
}
