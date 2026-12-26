using Avalonia.Controls;
using Avalonia.Platform.Storage;
using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Client.Vistas;

public partial class VistaCargaMarcas : UserControl
{
    public VistaCargaMarcas()
    {
        InitializeComponent();
        CargarArchivo.Click += async (_, _) => await CargarArchivoAsync();
    }

    private async Task CargarArchivoAsync()
    {
        if (DataContext is not CargaMarcasViewModel vm || TopLevel.GetTopLevel(this)?.StorageProvider is not { } almacenamiento)
        {
            return;
        }

        var elegidos = await almacenamiento.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Marcas por código de artículo",
            FileTypeFilter = [new FilePickerFileType("CSV o texto") { Patterns = ["*.csv", "*.txt"] }],
        });
        if (elegidos.Count == 0)
        {
            return;
        }

        try
        {
            await using var archivo = await elegidos[0].OpenReadAsync();
            using var memoria = new MemoryStream();
            await archivo.CopyToAsync(memoria);
            await vm.CargarArchivoAsync(memoria.ToArray());
        }
        catch (IOException)
        {
            vm.Error = "No se pudo leer el archivo. Si está abierto en Excel, cerralo y probá otra vez.";
        }
    }
}
