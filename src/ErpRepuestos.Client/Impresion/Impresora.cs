using System.Diagnostics;
using System.Drawing.Printing;
using System.Runtime.Versioning;

namespace ErpRepuestos.Client.Impresion;

/// <summary>Las impresoras de la PC. Separada para poder probar la pantalla sin una de verdad.</summary>
public interface IImpresora
{
    /// <summary>Nombres instalados, con la predeterminada primero.</summary>
    Task<IReadOnlyList<string>> ListarAsync();

    Task ImprimirAsync(IDocumentoImprimible impreso, string impresora, int copias);

    /// <summary>Abre un archivo con el programa predeterminado (el visor de PDF).</summary>
    void Abrir(string archivo);
}

/// <summary>En Windows imprime con el sistema de impresión propio; en Mac y Linux, con el comando "lp".</summary>
public sealed class Impresora : IImpresora
{
    /// <summary>Resolución de las hojas que se mandan a imprimir en Windows.</summary>
    private const int Ppp = 300;

    public async Task<IReadOnlyList<string>> ListarAsync()
    {
        if (OperatingSystem.IsWindows())
        {
            // Preguntarle a Windows puede tardar si hay una impresora de red apagada: que no trabe la pantalla.
            return await Task.Run(() => OperatingSystem.IsWindows() ? ListarWindows() : []);
        }

        try
        {
            var nombres = (await EjecutarAsync("lpstat", "-e")).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var predeterminada = (await EjecutarAsync("lpstat", "-d")).Split(':').Last().Trim();
            return nombres.OrderByDescending(n => n == predeterminada).ToList();
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return []; // Sin CUPS instalado no hay impresoras.
        }
    }

    public async Task ImprimirAsync(IDocumentoImprimible impreso, string impresora, int copias)
    {
        if (OperatingSystem.IsWindows())
        {
            await Task.Run(() =>
            {
                if (OperatingSystem.IsWindows())
                {
                    ImprimirWindows(impreso, impresora, copias);
                }
            });
            return;
        }

        var archivo = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.pdf");
        try
        {
            await File.WriteAllBytesAsync(archivo, impreso.Pdf());
            await EjecutarAsync("lp", "-d", impresora, "-n", copias.ToString(System.Globalization.CultureInfo.InvariantCulture), archivo);
        }
        finally
        {
            File.Delete(archivo);
        }
    }

    public void Abrir(string archivo) => Process.Start(new ProcessStartInfo(archivo) { UseShellExecute = true })?.Dispose();

    [SupportedOSPlatform("windows")]
    private static List<string> ListarWindows()
    {
        var predeterminada = new PrinterSettings().PrinterName;
        return PrinterSettings.InstalledPrinters.Cast<string>().OrderByDescending(n => n == predeterminada).ThenBy(n => n).ToList();
    }

    [SupportedOSPlatform("windows")]
    private static void ImprimirWindows(IDocumentoImprimible impreso, string impresora, int copias)
    {
        var hojas = impreso.Imagenes(Ppp);
        using var documento = new PrintDocument { DocumentName = impreso.NombreArchivo, PrintController = new StandardPrintController() };
        documento.PrinterSettings.PrinterName = impresora;
        if (!documento.PrinterSettings.IsValid)
        {
            throw new InvalidOperationException($"No se encuentra la impresora \"{impresora}\".");
        }

        documento.PrinterSettings.Copies = (short)copias;
        documento.DefaultPageSettings.Landscape = false;
        var a4 = documento.PrinterSettings.PaperSizes.Cast<PaperSize>().FirstOrDefault(p => p.Kind == PaperKind.A4);
        if (a4 is not null)
        {
            documento.DefaultPageSettings.PaperSize = a4;
        }

        var hoja = 0;
        documento.PrintPage += (_, e) =>
        {
            using var flujo = new MemoryStream(hojas[hoja]);
            using var imagen = System.Drawing.Image.FromStream(flujo);

            // La impresora empieza a contar desde donde puede imprimir: se corre para que el margen sea el del papel. Medidas en 1/100 de pulgada.
            e.Graphics!.DrawImage(imagen, -e.PageSettings.HardMarginX, -e.PageSettings.HardMarginY,
                DibujanteImpreso.Ancho / 72f * 100, DibujanteImpreso.Alto / 72f * 100);
            hoja++;
            e.HasMorePages = hoja < hojas.Count;
        };
        documento.Print();
    }

    private static async Task<string> EjecutarAsync(string programa, params string[] argumentos)
    {
        using var proceso = Process.Start(new ProcessStartInfo(programa, argumentos) { RedirectStandardOutput = true, RedirectStandardError = true })
            ?? throw new InvalidOperationException($"No se pudo ejecutar {programa}.");
        var error = proceso.StandardError.ReadToEndAsync();
        var salida = await proceso.StandardOutput.ReadToEndAsync();
        await proceso.WaitForExitAsync();
        return proceso.ExitCode == 0 ? salida : throw new InvalidOperationException((await error).Trim());
    }
}
