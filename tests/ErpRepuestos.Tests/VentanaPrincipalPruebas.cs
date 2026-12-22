using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;
using ErpRepuestos.Domain.Seguridad;

namespace ErpRepuestos.Tests;

public sealed class VentanaPrincipalPruebas
{
    private static readonly Sesion Admin = new(
        "admin", "Administrador", false, [RolesPredefinidos.Administrador], Permisos.Todos);

    // Ninguna de estas pruebas abre pantallas que hablen con el servidor.
    private static readonly ClienteApi SinApi = new ClienteApi(new HttpClient { BaseAddress = new Uri("http://localhost:1") });

    [Fact]
    public void Abrir_una_pantalla_ya_abierta_no_duplica_la_pestana()
    {
        var vm = new VentanaPrincipalViewModel(Admin, SinApi, SinApi, SinApi, SinApi);

        vm.AbrirCommand.Execute("Clientes");
        vm.AbrirCommand.Execute("Artículos");
        vm.AbrirCommand.Execute("Clientes");

        Assert.Equal(["Inicio", "Clientes", "Artículos"], vm.Pestanas.Select(p => p.Titulo));
        Assert.Equal("Clientes", vm.PestanaSeleccionada?.Titulo);
    }

    [Fact]
    public void La_pestana_de_inicio_no_se_cierra()
    {
        var vm = new VentanaPrincipalViewModel(Admin, SinApi, SinApi, SinApi, SinApi);

        vm.CerrarCommand.Execute(vm.Pestanas[0]);

        Assert.Single(vm.Pestanas);
    }

    [Fact]
    public void El_administrador_ve_todos_los_modulos()
    {
        var vm = new VentanaPrincipalViewModel(Admin, SinApi, SinApi, SinApi, SinApi);

        Assert.Equal(["Ventas", "Compras", "Bancos y cheques", "Stock", "Configuración"], vm.Modulos.Select(m => m.Titulo));
        Assert.Equal("Ventas", vm.ModuloSeleccionado?.Titulo);
    }

    [Fact]
    public void El_rol_consulta_no_puede_facturar_ni_remitir_pero_si_consultar_ventas()
    {
        var consulta = new Sesion("gris", "Consulta", false, [RolesPredefinidos.Consulta],
            RolesPredefinidos.PermisosIniciales[RolesPredefinidos.Consulta]);

        var vm = new VentanaPrincipalViewModel(consulta, SinApi, SinApi, SinApi, SinApi);

        Assert.Equal(["Ventas", "Stock"], vm.Modulos.Select(m => m.Titulo));
        var ventas = vm.Modulos[0].Grupos.Select(g => g.Titulo);
        Assert.Equal(["Clientes", "Consulta de ventas", "Libro IVA ventas"], ventas);
        Assert.True(vm.AbrirConsultaVentasCommand.CanExecute(null));
    }

    [Fact]
    public void Cualquier_usuario_puede_abrir_el_cambio_de_su_clave()
    {
        var consulta = new Sesion("gris", "Consulta", false, [RolesPredefinidos.Consulta],
            RolesPredefinidos.PermisosIniciales[RolesPredefinidos.Consulta]);

        var vm = new VentanaPrincipalViewModel(consulta, SinApi, SinApi, SinApi, SinApi, SinApi);
        vm.AbrirMiClaveCommand.Execute(null);

        Assert.IsType<MiClaveViewModel>(vm.PestanaSeleccionada);
        Assert.False(new VentanaPrincipalViewModel(consulta, SinApi, SinApi, SinApi, SinApi).AbrirMiClaveCommand.CanExecute(null));
    }

    [Fact]
    public void Un_grupo_con_una_sola_opcion_la_abre_directo()
    {
        var vm = new VentanaPrincipalViewModel(Admin, SinApi, SinApi, SinApi, SinApi);
        var consultaVentas = vm.Modulos[0].Grupos.Single(g => g.Titulo == "Consulta de ventas");
        var facturas = vm.Modulos[0].Grupos.Single(g => g.Titulo == "Facturas");

        Assert.True(consultaVentas.AccesoDirecto);
        Assert.True(facturas.TieneSubmenu);

        consultaVentas.Comando!.Execute(null);
        Assert.Equal("Consulta de ventas", vm.PestanaSeleccionada?.Titulo);
    }

    [Fact]
    public void Abrir_usuarios_desde_el_menu_crea_la_pantalla_de_usuarios()
    {
        var vm = new VentanaPrincipalViewModel(Admin, SinApi, SinApi, SinApi, SinApi);
        var seguridad = vm.Modulos.Single(m => m.Titulo == "Configuración").Grupos.Single(g => g.Titulo == "Seguridad");

        seguridad.Opciones.Single(o => o.Titulo == "Usuarios").Comando.Execute(null);

        Assert.IsType<UsuariosViewModel>(vm.PestanaSeleccionada);
    }

    [Fact]
    public void Cerrar_sesion_avisa_a_la_aplicacion()
    {
        var vm = new VentanaPrincipalViewModel(Admin, SinApi, SinApi, SinApi, SinApi);
        var cerrada = false;
        vm.SesionCerrada += () => cerrada = true;

        vm.CerrarSesionCommand.Execute(null);

        Assert.True(cerrada);
    }
}
