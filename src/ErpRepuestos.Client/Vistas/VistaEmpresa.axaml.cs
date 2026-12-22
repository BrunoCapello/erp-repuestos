using Avalonia.Controls;
using Avalonia.Platform.Storage;
using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Client.Vistas;

public partial class VistaEmpresa : UserControl
{
    /// <summary>Igual que el tope de la API: un archivo más grande ni se lee.</summary>
    private const int MaximoLogo = Domain.Configuracion.Empresa.TamanoMaximoLogo;

    public VistaEmpresa()
    {
        InitializeComponent();
        ElegirLogo.Click += async (_, _) => await ElegirLogoAsync();
    }

    private async Task ElegirLogoAsync()
    {
        if (DataContext is not EmpresaViewModel vm || TopLevel.GetTopLevel(this)?.StorageProvider is not { } almacenamiento)
        {
            return;
        }

        var elegidos = await almacenamiento.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Logo de la empresa",
            FileTypeFilter = [new FilePickerFileType("Imagen") { Patterns = ["*.png", "*.jpg", "*.jpeg"] }],
        });
        if (elegidos.Count == 0)
        {
            return;
        }

        if ((await elegidos[0].GetBasicPropertiesAsync()).Size > MaximoLogo)
        {
            vm.Error = "La imagen pesa más de 512 KB: achicala y probá de nuevo.";
            return;
        }

        await using var flujo = await elegidos[0].OpenReadAsync();
        using var memoria = new MemoryStream();
        await flujo.CopyToAsync(memoria);
        vm.Logo = memoria.ToArray();
        vm.Error = null;
    }
}
