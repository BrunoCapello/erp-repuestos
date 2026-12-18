using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Tests;

public sealed class VentanaPrincipalPruebas
{
    [Fact]
    public void Abrir_una_pantalla_ya_abierta_no_duplica_la_pestana()
    {
        var vm = new VentanaPrincipalViewModel();

        vm.AbrirCommand.Execute("Clientes");
        vm.AbrirCommand.Execute("Artículos");
        vm.AbrirCommand.Execute("Clientes");

        Assert.Equal(["Inicio", "Clientes", "Artículos"], vm.Pestanas.Select(p => p.Titulo));
        Assert.Equal("Clientes", vm.PestanaSeleccionada?.Titulo);
    }

    [Fact]
    public void La_pestana_de_inicio_no_se_cierra()
    {
        var vm = new VentanaPrincipalViewModel();

        vm.CerrarCommand.Execute(vm.Pestanas[0]);

        Assert.Single(vm.Pestanas);
    }
}
