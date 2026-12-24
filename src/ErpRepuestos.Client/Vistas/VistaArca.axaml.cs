using Avalonia.Controls;
using Avalonia.Platform.Storage;
using ErpRepuestos.Client.VistaModelos;

namespace ErpRepuestos.Client.Vistas;

public partial class VistaArca : UserControl
{
    public VistaArca()
    {
        InitializeComponent();
        ElegirCertificado.Click += async (_, _) =>
        {
            if (DataContext is ArcaViewModel vm && await ElegirAsync(vm, "Certificado de ARCA", "*.crt", "*.cer", "*.pem", "*.pfx", "*.p12") is { } archivo)
            {
                vm.Certificado = archivo;
            }
        };
        ElegirClave.Click += async (_, _) =>
        {
            if (DataContext is ArcaViewModel vm && await ElegirAsync(vm, "Clave privada", "*.key", "*.pem") is { } archivo)
            {
                vm.Clave = archivo;
            }
        };
        CrearPedido.Click += async (_, _) => await CrearPedidoAsync();
    }

    private async Task<(string, byte[])?> ElegirAsync(ArcaViewModel vm, string titulo, params string[] extensiones)
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } almacenamiento)
        {
            return null;
        }

        var elegidos = await almacenamiento.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = titulo,
            FileTypeFilter = [new FilePickerFileType(titulo) { Patterns = extensiones }, FilePickerFileTypes.All],
        });
        if (elegidos.Count == 0)
        {
            return null;
        }

        try
        {
            await using var archivo = await elegidos[0].OpenReadAsync();
            using var memoria = new MemoryStream();
            await archivo.CopyToAsync(memoria);
            return (elegidos[0].Name, memoria.ToArray());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            vm.Error = "No se pudo leer el archivo.";
            return null;
        }
    }

    private async Task CrearPedidoAsync()
    {
        if (DataContext is not ArcaViewModel vm || TopLevel.GetTopLevel(this)?.StorageProvider is not { } almacenamiento)
        {
            return;
        }

        // Primero dónde: si se cancela, no se descarta la clave de un pedido anterior.
        var destino = await almacenamiento.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Guardar el pedido de certificado",
            SuggestedFileName = $"pedido-arca-{vm.Ambiente.Valor.ToLowerInvariant()}.csr",
        });
        if (destino is null || await vm.CrearPedidoAsync() is not { } pedido)
        {
            return;
        }

        try
        {
            await using var archivo = await destino.OpenWriteAsync();
            archivo.SetLength(0);
            await using var escritor = new StreamWriter(archivo);
            await escritor.WriteAsync(pedido.Texto);
            vm.Mensaje = "Pedido guardado. Subilo a ARCA y después cargá acá el certificado que te da (no hace falta la clave: quedó en el servidor).";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            vm.Error = "No se pudo guardar el pedido.";
        }
    }
}
