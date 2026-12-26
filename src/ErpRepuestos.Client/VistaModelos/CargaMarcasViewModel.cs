using System.Collections.ObjectModel;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Articulos;

namespace ErpRepuestos.Client.VistaModelos;

public sealed partial class FilaCambioMarca(CambioMarcaDto dato) : ObservableObject
{
    public CambioMarcaDto Dato { get; } = dato;

    /// <summary>Ya tiene otra marca: no se le cambia salvo que se lo tilde.</summary>
    public bool Reemplaza => Dato.MarcaActual is not null;

    [ObservableProperty]
    private bool marcado = dato.MarcaActual is null;
}

/// <summary>Pone la marca a muchos artículos juntos, con un archivo o pegando dos columnas de Excel. Muestra los cambios antes de guardar.</summary>
public sealed partial class CargaMarcasViewModel(IApiArticulos api)
    : PestanaViewModel(Titulos.CargaMarcas, "Pone la marca a varios artículos por código. Primero muestra los cambios.")
{
    public ObservableCollection<FilaCambioMarca> Revision { get; } = [];

    /// <summary>Un artículo por renglón: código y marca.</summary>
    [ObservableProperty]
    private string texto = "";

    [ObservableProperty]
    private bool revisado;

    [ObservableProperty]
    private string textoRevision = "";

    [ObservableProperty]
    private string? error;

    [ObservableProperty]
    private string? mensaje;

    /// <summary>Si se cambia lo pegado hay que revisar otra vez.</summary>
    partial void OnTextoChanged(string value) => Revisado = false;

    [RelayCommand]
    private async Task RevisarAsync()
    {
        (Error, Mensaje, Revisado) = (null, null, false);
        Revision.Clear();
        var (filas, sinMarca) = Leer(Texto);
        if (filas.Count == 0)
        {
            Error = "No hay ningún renglón con código y marca.";
            return;
        }

        var r = await api.CargarMarcasAsync(new CargarMarcasDto(filas, Simular: true));
        if (r.Valor is not { } v)
        {
            Error = r.Error;
            return;
        }

        // Los que ya tienen otra marca van primero y sin tildar, para que no se pisen sin querer entre cientos.
        foreach (var fila in v.Cambios.Select(c => new FilaCambioMarca(c)).OrderByDescending(f => f.Reemplaza))
        {
            Revision.Add(fila);
        }

        List<string> partes = [Cuantos(v.Cambios.Count, "artículo para cambiar.", "artículos para cambiar.")];
        var reemplazan = Revision.Count(f => f.Reemplaza);
        if (reemplazan > 0)
        {
            partes.Add(Cuantos(reemplazan, "ya tiene otra marca: quedó sin tildar.", "ya tienen otra marca: quedaron sin tildar."));
        }

        if (v.YaEstaban > 0)
        {
            partes.Add(Cuantos(v.YaEstaban, "ya tenía esa marca.", "ya tenían esa marca."));
        }

        if (sinMarca > 0)
        {
            partes.Add(Cuantos(sinMarca, "renglón sin marca, que se saltea.", "renglones sin marca, que se saltean."));
        }

        if (v.MarcasNuevas.Count > 0)
        {
            partes.Add($"Se {(v.MarcasNuevas.Count == 1 ? "crea 1 marca" : $"crean {v.MarcasNuevas.Count} marcas")}: {Algunos(v.MarcasNuevas)}.");
        }

        if (v.NoEncontrados.Count > 0)
        {
            partes.Add($"No existen: {Algunos(v.NoEncontrados)}. Fijate si Excel les sacó los ceros de adelante.");
        }

        TextoRevision = string.Join(" ", partes);
        Revisado = true;
    }

    /// <summary>Lee un CSV sin pasar por Excel, que les saca los ceros de adelante a los códigos, y lo revisa.</summary>
    public Task CargarArchivoAsync(byte[] datos)
    {
        Texto = Decodificar(datos);
        return RevisarAsync();
    }

    [RelayCommand]
    private void MarcarTodos()
    {
        var marcar = Revision.Any(f => !f.Marcado);
        foreach (var f in Revision)
        {
            f.Marcado = marcar;
        }
    }

    [RelayCommand]
    private async Task GuardarAsync()
    {
        Error = null;
        var elegidos = Revision.Where(f => f.Marcado).Select(f => new MarcaDeArticuloDto(f.Dato.Codigo, f.Dato.MarcaNueva)).ToList();
        if (elegidos.Count == 0)
        {
            Error = "No hay ninguno tildado.";
            return;
        }

        var r = await api.CargarMarcasAsync(new CargarMarcasDto(elegidos));
        if (r.Valor is not { } hecho)
        {
            Error = r.Error;
            return;
        }

        Texto = "";
        Revision.Clear();
        Mensaje = Cuantos(hecho.Cambios.Count, "artículo con la marca nueva.", "artículos con la marca nueva.");
    }

    /// <summary>
    /// Las columnas se ubican por el título ("Código" y "Marca"); sin títulos, son las dos primeras.
    /// </summary>
    private static (List<MarcaDeArticuloDto> Filas, int SinMarca) Leer(string texto)
    {
        var renglones = texto.TrimStart('\uFEFF').Split(['\n', '\r'], StringSplitOptions.RemoveEmptyEntries).Where(l => l.Trim().Length > 0).ToList();
        if (renglones.Count == 0)
        {
            return ([], 0);
        }

        var separador = renglones[0].Contains('\t') ? '\t' : renglones[0].Contains(';') ? ';' : ',';
        var titulos = Columnas(renglones[0], separador);
        var (codigo, marca) = (0, 1);
        if (!titulos[0].Any(char.IsDigit))
        {
            renglones.RemoveAt(0);
            codigo = Math.Max(0, titulos.FindIndex(t => t.StartsWith("cod", StringComparison.OrdinalIgnoreCase) || t.StartsWith("cód", StringComparison.OrdinalIgnoreCase)));
            marca = titulos.FindIndex(t => t.Equals("marca", StringComparison.OrdinalIgnoreCase)) is >= 0 and var i ? i : 1;
        }

        var filas = renglones.Select(l => Columnas(l, separador))
            .Select(c => new MarcaDeArticuloDto(c.ElementAtOrDefault(codigo) ?? "", c.ElementAtOrDefault(marca) ?? "")).Where(f => f.Codigo.Length > 0).ToList();
        return (filas.Where(f => f.Marca.Length > 0).ToList(), filas.Count(f => f.Marca.Length == 0));
    }

    /// <summary>Un renglón de CSV: entre comillas el separador no cuenta, y dos comillas seguidas son una.</summary>
    private static List<string> Columnas(string renglon, char separador)
    {
        List<string> columnas = [];
        var actual = new StringBuilder();
        var entreComillas = false;
        for (var i = 0; i < renglon.Length; i++)
        {
            var c = renglon[i];
            if (c == '"' && entreComillas && i + 1 < renglon.Length && renglon[i + 1] == '"')
            {
                actual.Append('"');
                i++;
            }
            else if (c == '"' && (entreComillas || string.IsNullOrWhiteSpace(actual.ToString())))
            {
                entreComillas = !entreComillas;
            }
            else if (c == separador && !entreComillas)
            {
                columnas.Add(actual.ToString().Trim());
                actual.Clear();
            }
            else
            {
                actual.Append(c);
            }
        }

        columnas.Add(actual.ToString().Trim());
        return columnas;
    }

    /// <summary>Excel guarda los CSV comunes sin UTF-8: si no lo es, se lee como los guarda Windows, para no perder las eñes.</summary>
    private static string Decodificar(byte[] datos)
    {
        try
        {
            return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(datos);
        }
        catch (DecoderFallbackException)
        {
            return Encoding.Latin1.GetString(datos);
        }
    }

    private static string Algunos(IReadOnlyList<string> todos)
    {
        const int mostrar = 15;
        return string.Join(", ", todos.Take(mostrar)) + (todos.Count > mostrar ? $" y {todos.Count - mostrar} más" : "");
    }

    private static string Cuantos(int n, string uno, string varios) => $"{n} {(n == 1 ? uno : varios)}";
}
