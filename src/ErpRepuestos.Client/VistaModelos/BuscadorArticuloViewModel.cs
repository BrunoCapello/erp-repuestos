using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Articulos;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>
/// La barra para elegir un artículo: código propio, código de origen o palabras de la descripción, y Enter. Con una sola
/// coincidencia lo elige; con más de una despliega la lista y elige la persona.
/// </summary>
public sealed partial class BuscadorArticuloViewModel(IApiArticulos api) : ObservableObject
{
    public const string Ayuda = "Código, código de origen o descripción, y Enter";

    private int ultimaBusqueda;

    /// <summary>El texto del artículo ya elegido: Enter sin cambiarlo sigue de largo.</summary>
    private string? yaElegido;

    [ObservableProperty] private string texto = "";

    public ObservableCollection<ArticuloResumenDto> Coincidencias { get; } = [];

    [ObservableProperty] private ArticuloResumenDto? coincidencia;

    [ObservableProperty] private bool mostrarCoincidencias;

    [ObservableProperty] private string? error;

    /// <summary>Lo que se ve es el artículo elegido. Si no, se escribió otra cosa y falta el Enter.</summary>
    public bool AlDia => yaElegido is not null && Texto.Trim() == yaElegido;

    /// <summary>Se eligió uno.</summary>
    public event Func<ArticuloResumenDto, Task>? Elegido;

    /// <summary>Enter sobre el que ya estaba elegido: la pantalla pasa al campo siguiente.</summary>
    public event Action? Seguir;

    /// <summary>Pide el foco: "Texto" o "Coincidencias".</summary>
    public event Action<string>? FocoPedido;

    [RelayCommand]
    public async Task BuscarAsync()
    {
        var buscado = Texto.Trim();
        if (buscado.Length == 0)
        {
            return;
        }

        Error = null;
        if (buscado == yaElegido)
        {
            Seguir?.Invoke();
            return;
        }

        var esta = ++ultimaBusqueda;
        var r = await api.ElegirArticuloAsync(buscado);
        if (esta != ultimaBusqueda)
        {
            return;
        }

        if (!r.Correcto)
        {
            Error = r.Error;
            return;
        }

        Coincidencias.Clear();
        foreach (var a in r.Valor!.Articulos)
        {
            Coincidencias.Add(a);
        }

        Coincidencia = Coincidencias.FirstOrDefault();
        switch (Coincidencias.Count)
        {
            case 0:
                Error = SinResultados(buscado);
                break;
            case 1:
                await ElegirAsync();
                break;
            default:
                MostrarCoincidencias = true;
                FocoPedido?.Invoke("Coincidencias");
                break;
        }
    }

    /// <summary>Enter o doble clic en una coincidencia.</summary>
    [RelayCommand]
    public async Task ElegirAsync()
    {
        MostrarCoincidencias = false;
        if (Coincidencia is not { } a)
        {
            return;
        }

        Mostrar(a.Codigo, a.Descripcion);
        if (Elegido is not null)
        {
            await Elegido(a);
        }
    }

    /// <summary>Esc en la lista.</summary>
    public void Cerrar()
    {
        MostrarCoincidencias = false;
        FocoPedido?.Invoke("Texto");
    }

    public void Mostrar(string? codigo, string? descripcion) => Texto = yaElegido = $"{codigo} · {descripcion}".Trim();

    public void Limpiar()
    {
        ultimaBusqueda++;
        yaElegido = null;
        Texto = "";
        Error = null;
        MostrarCoincidencias = false;
    }

    public void Enfocar() => FocoPedido?.Invoke("Texto");

    public static string SinResultados(string texto) =>
        $"No hay ningún artículo activo con \"{texto}\" como código, código de origen ni descripción. Probá con menos palabras o más cortas (ej. cam 250).";
}
