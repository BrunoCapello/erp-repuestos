using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Client.Vistas;

/// <summary>Vista preliminar. Al abrirse toma el foco (Enter imprime, Esc sale) y al cerrarse lo devuelve a donde estaba.</summary>
public partial class VistaImpresion : UserControl
{
    private ImpresionViewModel? vm;
    private IInputElement? focoAnterior;

    public VistaImpresion()
    {
        InitializeComponent();
        Exportar.Click += async (_, _) => await Exportador.GuardarAsync(this);
        GuardarPdf.Click += async (_, _) => await GuardarPdfAsync();
        DataContextChanged += (_, _) => Cambio();
    }

    private void Cambio()
    {
        if (vm is not null)
        {
            vm.PropertyChanged -= AlCambiar;
        }

        var antes = vm;
        vm = DataContext as ImpresionViewModel;
        if (vm is not null)
        {
            vm.PropertyChanged += AlCambiar;
            if (antes is null)
            {
                // El comprobante recién cerrado pide el foco para el siguiente: se espera a que lo tenga para guardarlo.
                Dispatcher.UIThread.Post(() =>
                {
                    focoAnterior = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
                    Enfocar();
                }, DispatcherPriority.Background);
            }
        }
        else
        {
            var foco = focoAnterior;
            focoAnterior = null;
            Dispatcher.UIThread.Post(() => foco?.Focus(), DispatcherPriority.Input);
        }
    }

    private void AlCambiar(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ImpresionViewModel.ImpresoraElegida) or nameof(ImpresionViewModel.Impreso))
        {
            Dispatcher.UIThread.Post(Enfocar, DispatcherPriority.Background);
        }
    }

    private void Enfocar()
    {
        if (vm is null)
        {
            return;
        }

        // Solo mientras se abre: después, si el usuario está en un combo, no se le roba el foco.
        if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is ComboBox or TextBox && IsKeyboardFocusWithin)
        {
            return;
        }

        ((Control)(Imprimir.IsEffectivelyVisible && Imprimir.IsEffectivelyEnabled ? Imprimir : VerPdf)).Focus();
    }

    private async Task GuardarPdfAsync()
    {
        if (vm?.Impreso is not { } impreso || TopLevel.GetTopLevel(this)?.StorageProvider is not { } almacenamiento)
        {
            return;
        }

        var archivo = await almacenamiento.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Guardar PDF",
            SuggestedFileName = impreso.NombreArchivo + ".pdf",
            DefaultExtension = "pdf",
            FileTypeChoices = [new FilePickerFileType("PDF") { Patterns = ["*.pdf"] }],
        });
        if (archivo is null)
        {
            return;
        }

        await using var flujo = await archivo.OpenWriteAsync();
        flujo.SetLength(0);
        await flujo.WriteAsync(vm.Pdf());
    }
}
