using System.Net;
using System.Net.Http.Json;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;
using ErpRepuestos.Contratos.Compras;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Domain.Seguridad;

namespace ErpRepuestos.Tests;

/// <summary>Maestro de proveedores, con datos inventados.</summary>
public sealed class ProveedoresPruebas(BaseDeDatosDePrueba bd) : PruebasConApi(bd)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static GuardarProveedorDto Datos(string razon, string? codigo = null, string? cuit = null) =>
        new(codigo, razon, null, cuit, "ConsumidorFinal");

    [Fact]
    public async Task Alta_con_codigo_automatico_ceros_adelante_y_busqueda()
    {
        var conCero = await EnviarAsync<ProveedorDto>("/proveedores", Datos("Distribuidora del Sur", "00121"));
        var nuevo = await EnviarAsync<ProveedorDto>("/proveedores", Datos("Importadora Oeste"));

        Assert.Equal("00121", conCero.Codigo);
        Assert.True(long.Parse(nuevo.Codigo) > 121);
        Assert.Equal(conCero.Id, (await LeerAsync<ProveedorDto>("/proveedores/codigo/121")).Id);
        Assert.Equal(conCero.Id, Assert.Single((await LeerAsync<PaginaDto<ProveedorResumenDto>>("/proveedores?texto=sur distri")).Items).Id);
        await RechazaAsync("/proveedores", Datos("Otro", "00121"), "Ya existe");
    }

    [Fact]
    public async Task El_mismo_cuit_no_se_carga_dos_veces()
    {
        var datos = Datos("Fábrica Demo", cuit: "30-71234567-1") with { CondicionIva = "ResponsableInscripto" };
        var original = await EnviarAsync<ProveedorDto>("/proveedores", datos);

        await RechazaAsync("/proveedores", datos with { RazonSocial = "Fábrica Demo SA" }, "Ya hay un proveedor con ese CUIT");
        await RechazaAsync("/proveedores", datos with { Cuit = null }, "hace falta el CUIT");
        await RechazaAsync("/proveedores", Datos("X") with { Bonificacion = 120 }, "0 a 100");

        // Dado de baja no aparece, salvo que se pida.
        await EnviarAsync<ProveedorDto>($"/proveedores/{original.Id}/baja", new { });
        Assert.Empty((await LeerAsync<PaginaDto<ProveedorResumenDto>>("/proveedores?texto=fábrica demo")).Items);
        Assert.Single((await LeerAsync<PaginaDto<ProveedorResumenDto>>("/proveedores?texto=fábrica demo&inactivos=true")).Items);
    }

    [Fact]
    public async Task Alta_y_edicion_desde_la_pantalla()
    {
        var vm = new ProveedoresViewModel(new ClienteApi(Admin));
        await vm.IniciarAsync();
        vm.NuevoCommand.Execute(null);
        vm.RazonSocial = "Cubiertas La Rueda";
        vm.Cuit = "20-12345678-6";
        vm.DiasVencimiento = 45;
        vm.Bonificacion = 12.5m;
        vm.Contacto = "Compras";
        await vm.GuardarCommand.ExecuteAsync(null);

        Assert.Null(vm.Error);
        Assert.False(vm.Editando);
        Assert.Equal((45, 12.5m, "20-12345678-6"), (vm.Ficha!.Datos.DiasVencimiento, vm.Ficha.Datos.Bonificacion, vm.Cuit));

        vm.EditarCommand.Execute(null);
        vm.RazonSocial = "";
        await vm.GuardarCommand.ExecuteAsync(null);
        Assert.Contains("razón social", vm.Error);

        vm.CancelarCommand.Execute(null);
        Assert.Equal("Cubiertas La Rueda", vm.RazonSocial);
        await vm.DarDeBajaCommand.ExecuteAsync(null);
        Assert.False(vm.Seleccionado!.Activo);
        Assert.True(vm.ReactivarCommand.CanExecute(null));
    }

    [Fact]
    public async Task Sin_permiso_de_compras_no_se_ven()
    {
        await EnviarAsync<object>("/usuarios", new CrearUsuarioDto("solomira", "Solo mira", RolesPredefinidos.Consulta, "1234", null));
        var consulta = await Api.ComoAsync("solomira", "1234");
        await consulta.PostAsJsonAsync("/auth/cambiar-clave", new { claveActual = "1234", claveNueva = "4321" }, Token);
        consulta = await Api.ComoAsync("solomira", "4321");
        Assert.Equal(HttpStatusCode.Forbidden, (await consulta.GetAsync("/proveedores", Token)).StatusCode);
    }
}
