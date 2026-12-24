using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ErpRepuestos.Client.Comportamientos;
using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Client.Vistas;

/// <summary>
/// El pie de la ficha. También lleva el cursor al primer campo que se puede escribir, al tocar Nuevo o con doble clic o Enter
/// en una fila de la lista, así se comporta igual en todas las pantallas.
/// </summary>
public partial class PieAbm : UserControl
{
    private AbmViewModel? vm;
    private bool conLista;

    public PieAbm() => InitializeComponent();

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (!conLista && Ficha is { } ficha && Pantalla?.GetVisualDescendants().OfType<DataGrid>().FirstOrDefault(g => !ficha.IsVisualAncestorOf(g)) is { } lista)
        {
            conLista = true;
            Listado.AlAbrir(lista, () =>
            {
                EnfocarFicha();
                return Task.CompletedTask;
            });
        }
    }

    protected override void OnLoaded(RoutedEventArgs e)
    {
        base.OnLoaded(e);
        vm?.AlMostrar();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (vm is not null)
        {
            vm.PropertyChanged -= AlCambiar;
        }

        vm = DataContext as AbmViewModel;
        if (vm is not null)
        {
            vm.PropertyChanged += AlCambiar;
        }
    }

    private Control? Ficha => this.GetVisualAncestors().OfType<Border>().FirstOrDefault(Teclado.GetEnterAvanza);

    private UserControl? Pantalla => this.GetVisualAncestors().OfType<UserControl>().FirstOrDefault();

    private void AlCambiar(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AbmViewModel.EsNuevo) && vm is { EsNuevo: true })
        {
            // Después de que los campos se habiliten.
            Dispatcher.UIThread.Post(EnfocarFicha, DispatcherPriority.Background);
        }
        else if (e.PropertyName == nameof(AbmViewModel.Confirmando) && vm is { Confirmando: true, EnfocaConfirmar: true })
        {
            Dispatcher.UIThread.Post(() => Si.Focus(NavigationMethod.Tab), DispatcherPriority.Background);
        }
    }

    private void EnfocarFicha() => Teclado.Enfocar(Ficha?.GetVisualDescendants().OfType<TextBox>()
        .FirstOrDefault(t => t is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true, IsReadOnly: false }));
}
