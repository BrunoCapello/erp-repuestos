using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using ErpRepuestos.Client.VistaModelos;
using ErpRepuestos.Client.Vistas;

namespace ErpRepuestos.Client;

public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime escritorio)
        {
            escritorio.MainWindow = new VentanaPrincipal { DataContext = new VentanaPrincipalViewModel() };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
