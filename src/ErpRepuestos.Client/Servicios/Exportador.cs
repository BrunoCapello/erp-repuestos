using System.Globalization;
using System.Text;
using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace ErpRepuestos.Client.Servicios;

/// <summary>Una tabla para guardar en un archivo que abre Excel.</summary>
public sealed record TablaExportable(string Nombre, IReadOnlyList<string> Titulos, IReadOnlyList<object?[]> Filas);

/// <summary>Pantallas con el botón "Exportar a Excel": devuelven lo que se está viendo.</summary>
public interface IExportable
{
    TablaExportable? Exportar();
}

/// <summary>Guarda listados en CSV con ";" y coma decimal: en una PC en español, Excel lo abre directo en columnas.</summary>
public static class Exportador
{
    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-AR");

    /// <summary>Exporta lo que se está viendo en la pantalla (su DataContext).</summary>
    public static async Task GuardarAsync(Control pantalla)
    {
        if ((pantalla.DataContext as IExportable)?.Exportar() is { } tabla)
        {
            await GuardarAsync(pantalla, tabla);
        }
    }

    private static async Task GuardarAsync(Control origen, TablaExportable tabla)
    {
        if (TopLevel.GetTopLevel(origen)?.StorageProvider is not { } almacenamiento)
        {
            return;
        }

        var archivo = await almacenamiento.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Exportar a Excel",
            SuggestedFileName = $"{tabla.Nombre} {DateTime.Now:yyyy-MM-dd}.csv",
            DefaultExtension = "csv",
            FileTypeChoices = [new FilePickerFileType("CSV (Excel)") { Patterns = ["*.csv"] }],
        });
        if (archivo is null)
        {
            return;
        }

        await using var flujo = await archivo.OpenWriteAsync();
        flujo.SetLength(0);
        await using var escritor = new StreamWriter(flujo, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        await escritor.WriteAsync(Csv(tabla));
    }

    public static string Csv(TablaExportable tabla)
    {
        var texto = new StringBuilder();
        texto.AppendJoin(';', tabla.Titulos.Select(t => Celda(t))).Append("\r\n");
        foreach (var fila in tabla.Filas)
        {
            texto.AppendJoin(';', fila.Select(Celda)).Append("\r\n");
        }

        return texto.ToString();
    }

    private static string Celda(object? valor)
    {
        var texto = valor switch
        {
            null => "",
            decimal d => d.ToString("0.####", Cultura),
            DateOnly f => f.ToString("dd/MM/yyyy", Cultura),
            IFormattable f => f.ToString(null, Cultura),
            _ => valor.ToString() ?? "",
        };

        // Un texto que empieza así Excel lo tomaría como fórmula: con el apóstrofo queda como texto.
        if (valor is string && texto.Length > 0 && texto[0] is '=' or '+' or '-' or '@')
        {
            texto = "'" + texto;
        }

        return texto.IndexOfAny([';', '"', '\n', '\r']) >= 0 ? $"\"{texto.Replace("\"", "\"\"")}\"" : texto;
    }
}
