using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;
using ErpRepuestos.Client.Vistas;

namespace ErpRepuestos.Client;

/// <summary>
/// Arranque y navegación entre ventanas: ingreso → (cambio de clave si hace falta) → principal.
/// Al cerrar sesión se vuelve al ingreso.
/// </summary>
public partial class App : Application
{
    private IClassicDesktopStyleApplicationLifetime escritorio = null!;
    private ClienteApi api = null!;

    public override void Initialize()
    {
        // Fechas y números en formato argentino (dd/MM/yyyy, coma decimal), sin importar cómo esté configurada la PC.
        var argentina = CultureInfo.GetCultureInfo("es-AR");
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = argentina;
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = argentina;
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime)
        {
            escritorio = lifetime;
            var configuracion = ConfiguracionCliente.Cargar();
            api = new ClienteApi(new HttpClient { BaseAddress = configuracion.ApiUrl, Timeout = TimeSpan.FromSeconds(20) });
            MostrarIngreso(anterior: null);
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void MostrarIngreso(Window? anterior)
    {
        var vm = new LoginViewModel(api);
        var ventana = new VentanaLogin { DataContext = vm };
        vm.Ingreso += sesion =>
        {
            if (sesion.DebeCambiarClave)
            {
                MostrarCambioClave(sesion, ventana);
            }
            else
            {
                MostrarPrincipal(sesion, ventana);
            }
        };
        Reemplazar(anterior, ventana);
    }

    private void MostrarCambioClave(Sesion sesion, Window anterior)
    {
        var vm = new CambioClaveViewModel(api, sesion);
        var ventana = new VentanaCambioClave { DataContext = vm };
        vm.ClaveCambiada += nueva => MostrarPrincipal(nueva, ventana);
        Reemplazar(anterior, ventana);
        _ = vm.CargarReglasAsync();
    }

    private void MostrarPrincipal(Sesion sesion, Window anterior)
    {
        var vm = new VentanaPrincipalViewModel(sesion, api, api, api, api, api, api, api, api, api.CuentasClientes, api, api, api.CuentasProveedores, api);
        var ventana = new VentanaPrincipal { DataContext = vm };
        vm.SesionCerrada += () =>
        {
            api.CerrarSesion();
            MostrarIngreso(ventana);
        };
        Reemplazar(anterior, ventana);
    }

    /// <summary>Muestra la ventana nueva antes de cerrar la anterior, así la aplicación no se cierra.</summary>
    private void Reemplazar(Window? anterior, Window nueva)
    {
        escritorio.MainWindow = nueva;
        nueva.Show();
        anterior?.Close();
    }
}
