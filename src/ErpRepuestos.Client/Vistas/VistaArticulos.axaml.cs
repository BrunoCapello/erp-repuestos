using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using ErpRepuestos.Client.VistaModelos;
using ErpRepuestos.Contratos.Articulos;

namespace ErpRepuestos.Client.Vistas;

public partial class VistaArticulos : UserControl
{
    private ArticulosViewModel? vm;

    public VistaArticulos()
    {
        InitializeComponent();
        ElegirFoto.Click += async (_, _) => await ElegirFotoAsync();
        Grilla.LoadingRow += (_, e) => e.Row.Classes.Set("inactivo", e.Row.DataContext is ArticuloResumenDto { Activo: false });
    }

    private async Task ElegirFotoAsync()
    {
        if (vm is null || TopLevel.GetTopLevel(this)?.StorageProvider is not { } almacenamiento)
        {
            return;
        }

        var elegidos = await almacenamiento.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Foto del artículo",
            FileTypeFilter = [new FilePickerFileType("Imagen") { Patterns = ["*.png", "*.jpg", "*.jpeg"] }],
        });
        if (elegidos.Count == 0)
        {
            return;
        }

        await using var flujo = await elegidos[0].OpenReadAsync();
        using var memoria = new MemoryStream();
        await flujo.CopyToAsync(memoria);
        vm.PonerFoto(memoria.ToArray());
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (vm is not null)
        {
            vm.PropertyChanged -= AlCambiar;
        }

        vm = DataContext as ArticulosViewModel;
        if (vm is not null)
        {
            vm.PropertyChanged += AlCambiar;
            MostrarPrecios();
        }
    }

    private void AlCambiar(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ArticulosViewModel.Lista))
        {
            MostrarPrecios();
        }
    }

    /// <summary>De las columnas de precios quedan a la vista las de la lista elegida.</summary>
    private void MostrarPrecios()
    {
        foreach (var columna in Grilla.Columns.Where(c => c.Tag is string))
        {
            columna.IsVisible = Equals(columna.Tag, vm?.Lista.Valor);
        }
    }
}
