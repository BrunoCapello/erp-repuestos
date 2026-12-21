using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Tests;

public sealed class LoginClientePruebas
{
    private static readonly Sesion SesionNueva = new("ana", "Ana", true, [], []);

    [Fact]
    public void No_se_puede_ingresar_con_campos_vacios()
    {
        var vm = new LoginViewModel(new ApiFalsa());

        Assert.False(vm.IngresarCommand.CanExecute(null));
        vm.Usuario = "ana";
        Assert.False(vm.IngresarCommand.CanExecute(null));
        vm.Clave = "x";
        Assert.True(vm.IngresarCommand.CanExecute(null));
    }

    [Fact]
    public async Task Error_del_servidor_se_muestra_y_borra_la_clave()
    {
        var vm = new LoginViewModel(new ApiFalsa { Ingreso = ResultadoApi<Sesion>.Falla("Usuario o clave incorrectos.") })
        {
            Usuario = "ana",
            Clave = "mal",
        };

        await vm.IngresarCommand.ExecuteAsync(null);

        Assert.Equal("Usuario o clave incorrectos.", vm.Error);
        Assert.Equal("", vm.Clave);
    }

    [Fact]
    public async Task Ingreso_correcto_dispara_el_evento_con_la_sesion()
    {
        var vm = new LoginViewModel(new ApiFalsa { Ingreso = ResultadoApi<Sesion>.Ok(SesionNueva) })
        {
            Usuario = " ana ",
            Clave = "Clave1234",
        };
        Sesion? recibida = null;
        vm.Ingreso += s => recibida = s;

        await vm.IngresarCommand.ExecuteAsync(null);

        Assert.Same(SesionNueva, recibida);
    }

    [Fact]
    public async Task Cambio_de_clave_valida_que_coincidan_antes_de_llamar_al_servidor()
    {
        var api = new ApiFalsa();
        var vm = new CambioClaveViewModel(api, SesionNueva)
        {
            ClaveActual = "Clave1234",
            ClaveNueva = "Nueva1234",
            RepetirClave = "Otra1234",
        };

        await vm.CambiarCommand.ExecuteAsync(null);

        Assert.Equal("La clave nueva y la repetición no coinciden.", vm.Error);
        Assert.Equal(0, api.LlamadasCambioClave);
    }

    [Fact]
    public async Task Cambio_de_clave_voluntario_limpia_los_campos_y_avisa()
    {
        var api = new ApiFalsa();
        var vm = new MiClaveViewModel(api, SesionNueva);
        await vm.IniciarAsync();
        Assert.Equal("Mínimo 4 caracteres.", vm.Formulario.Reglas);
        Assert.StartsWith("Usuario: ana.", vm.Formulario.Mensaje);

        vm.Formulario.ClaveActual = "1234";
        vm.Formulario.ClaveNueva = "4321";
        vm.Formulario.RepetirClave = "4321";
        await vm.Formulario.CambiarCommand.ExecuteAsync(null);

        Assert.Equal(1, api.LlamadasCambioClave);
        Assert.Equal("", vm.Formulario.ClaveActual);
        Assert.Equal("", vm.Formulario.RepetirClave);
        Assert.StartsWith("Clave cambiada.", vm.Mensaje);
    }

    private sealed class ApiFalsa : IClienteApi
    {
        public ResultadoApi<Sesion> Ingreso { get; init; } = ResultadoApi<Sesion>.Falla("sin configurar");

        public int LlamadasCambioClave { get; private set; }

        public Task<ResultadoApi<Sesion>> IngresarAsync(string usuario, string clave) => Task.FromResult(Ingreso);

        public Task<ResultadoApi<Sesion>> CambiarClaveAsync(string claveActual, string claveNueva)
        {
            LlamadasCambioClave++;
            return Task.FromResult(ResultadoApi<Sesion>.Ok(SesionNueva));
        }

        public Task<string?> ObtenerReglasClaveAsync() => Task.FromResult<string?>("Mínimo 4 caracteres.");

        public void CerrarSesion()
        {
        }
    }
}
