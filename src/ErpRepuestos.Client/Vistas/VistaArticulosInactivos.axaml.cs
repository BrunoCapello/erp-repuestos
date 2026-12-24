using Avalonia.Controls;
using Avalonia.Platform.Storage;
using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Client.Vistas;

public partial class VistaArticulosInactivos : UserControl
{
    public VistaArticulosInactivos()
    {
        InitializeComponent();
        CargarArchivo.Click += async (_, _) => await CargarArchivoAsync();
    }

    private async Task CargarArchivoAsync()
    {
        if (DataContext is not ArticulosInactivosViewModel vm || TopLevel.GetTopLevel(this)?.StorageProvider is not { } almacenamiento)
        {
            return;
        }

        var elegidos = await almacenamiento.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Códigos para pasar a inactivos",
            FileTypeFilter = [new FilePickerFileType("CSV o texto") { Patterns = ["*.csv", "*.txt"] }],
        });
        if (elegidos.Count == 0)
        {
            return;
        }

        try
        {
            await using var archivo = await elegidos[0].OpenReadAsync();
            using var lector = new StreamReader(archivo);
            await vm.CargarArchivoAsync(await lector.ReadToEndAsync());
        }
        catch (IOException)
        {
            vm.ErrorPasar = "No se pudo leer el archivo. Si está abierto en Excel, cerralo y probá otra vez.";
        }
    }
}
