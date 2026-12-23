using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Client.Vistas;

public partial class VentanaPrincipal : Window
{
    public VentanaPrincipal()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, Atajos, RoutingStrategies.Tunnel);
        KeyDown += SinFoco;
        DataContextChanged += (_, _) =>
        {
            if (DataContext is VentanaPrincipalViewModel vm)
            {
                // Al abrir Ctrl+2 el foco va directo a la clave: se escribe y Enter.
                vm.CambioModoAbierto += () => Dispatcher.UIThread.Post(() =>
                {
                    if (ClaveModo.IsVisible)
                    {
                        ClaveModo.Focus();
                    }
                    else if (vm.AvisoModo is not null)
                    {
                        BotonModo.Focus(NavigationMethod.Tab);
                    }
                    else
                    {
                        ComboModo.Focus();
                    }
                }, DispatcherPriority.Input);
            }
        };
    }

    /// <summary>El sistema trabaja siempre a pantalla completa: si Windows la achica, vuelve. Minimizar sí se puede.</summary>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == WindowStateProperty && WindowState == WindowState.Normal)
        {
            Dispatcher.UIThread.Post(() => WindowState = WindowState.Maximized);
        }
    }

    /// <summary>
    /// Al guardar o cancelar, el botón que tenía el foco se deshabilita y no queda nada enfocado: la tecla llega solo a la ventana.
    /// Los atajos de la pantalla (Ctrl+N, Ctrl+S, F5, Esc) tienen que andar igual.
    /// </summary>
    private void SinFoco(object? sender, KeyEventArgs e)
    {
        if (!Equals(e.Source, this))
        {
            return;
        }

        foreach (var atajo in this.GetVisualDescendants().OfType<UserControl>().Where(p => p.IsEffectivelyVisible).SelectMany(p => p.KeyBindings).ToList())
        {
            if (e.Handled)
            {
                return;
            }

            atajo.TryHandle(e);
        }
    }

    /// <summary>
    /// Atajos que valen en cualquier pantalla. Se miran antes que el campo con el foco, y Ctrl+2 anda con el 2 de arriba
    /// y con el del teclado numérico.
    /// </summary>
    private void Atajos(object? sender, KeyEventArgs e)
    {
        if (DataContext is not VentanaPrincipalViewModel vm)
        {
            return;
        }

        var dos = e.Key is Key.D2 or Key.NumPad2 || e.PhysicalKey is PhysicalKey.Digit2 or PhysicalKey.NumPad2;
        ICommand? comando = (e.KeyModifiers, e.Key) switch
        {
            (KeyModifiers.Control, _) when dos => vm.PedirCambioModoCommand,
            (KeyModifiers.Control, Key.F10) => vm.AbrirConsultaVentasCommand,
            (KeyModifiers.None, Key.F4) => vm.AbrirFacturacionCommand,
            (KeyModifiers.None, Key.Escape) when vm.MostrarCambioModo => vm.CancelarCambioModoCommand,
            _ => null,
        };
        if (comando?.CanExecute(null) == true)
        {
            e.Handled = true;
            comando.Execute(null);
        }
    }
}
