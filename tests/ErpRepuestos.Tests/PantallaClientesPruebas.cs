using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Tests;

/// <summary>La pantalla de clientes contra la API real (base de prueba), con datos inventados.</summary>
public sealed class PantallaClientesPruebas(BaseDeDatosDePrueba bd) : IClassFixture<BaseDeDatosDePrueba>, IAsyncLifetime
{
    private ApiDePrueba api = null!;
    private ClienteApi cliente = null!;

    public async ValueTask InitializeAsync()
    {
        api = new ApiDePrueba(bd.CadenaConexion);
        cliente = new ClienteApi(await api.ComoAdminAsync());
    }

    public async ValueTask DisposeAsync() => await api.DisposeAsync();

    [Fact]
    public async Task Alta_busqueda_y_edicion_desde_la_pantalla()
    {
        var vm = new ClientesViewModel(cliente, puedeEditar: true);
        await vm.IniciarAsync();

        vm.NuevoCommand.Execute(null);
        vm.RazonSocial = "Repuestos La Curva";
        vm.Cuit = "20-12345678-6";
        vm.CondicionIva = ClientesViewModel.Condiciones[1];
        vm.Lista = ClientesViewModel.Listas[2];
        vm.Descuento = 15;
        vm.Recargo = 3;
        Assert.Equal("Paga el 87.55 % del precio de la lista mayorista.", vm.TextoAjuste.Replace(',', '.'));
        await vm.GuardarCommand.ExecuteAsync(null);

        Assert.Null(vm.Error);
        Assert.False(vm.Editando);
        Assert.Equal("20123456786", vm.Ficha!.Cuit);
        Assert.Equal("20-12345678-6", vm.Cuit);

        vm.FiltroRazonSocial.Texto = "la curva";
        await vm.BuscarCommand.ExecuteAsync(null);
        Assert.Contains(vm.Clientes, c => c.Id == vm.Ficha.Id);

        vm.EditarCommand.Execute(null);
        vm.Telefono = "11 5555-0000";
        await vm.GuardarCommand.ExecuteAsync(null);
        Assert.Equal(("11 5555-0000", "Cliente guardado."), (vm.Ficha!.Telefono, vm.Mensaje));
    }

    [Fact]
    public async Task Avisa_si_falta_el_cuit()
    {
        var vm = new ClientesViewModel(cliente, puedeEditar: true);
        await vm.IniciarAsync();
        vm.NuevoCommand.Execute(null);
        vm.RazonSocial = "Sin CUIT";
        vm.CondicionIva = ClientesViewModel.Condiciones[0];
        await vm.GuardarCommand.ExecuteAsync(null);

        Assert.True(vm.Editando);
        Assert.Contains("CUIT", vm.Error);
    }
}
