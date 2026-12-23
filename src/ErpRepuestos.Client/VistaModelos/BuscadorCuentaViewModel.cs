using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>
/// La barra para elegir un cliente o un proveedor: código, razón social (o nombre de fantasía) o CUIT, y Enter. Con una sola
/// coincidencia lo elige; con más de una despliega la lista y elige la persona.
/// </summary>
public sealed partial class BuscadorCuentaViewModel(IBuscadorCuentas cuentas) : ObservableObject
{
    public const string Ayuda = "Código, razón social o CUIT";

    public const string AyudaConEnter = Ayuda + ", y Enter";

    private int ultimaBusqueda;

    [ObservableProperty]
    private string texto = "";

    [ObservableProperty]
    private CuentaElegida? elegida;

    public ObservableCollection<CuentaElegida> Coincidencias { get; } = [];

    [ObservableProperty]
    private CuentaElegida? coincidencia;

    [ObservableProperty]
    private bool mostrarCoincidencias;

    [ObservableProperty]
    private string? error;

    /// <summary>Se eligió uno: la pantalla carga sus datos.</summary>
    public event Func<CuentaElegida, Task>? Cambio;

    /// <summary>Pide el foco: "Texto" o "Coincidencias".</summary>
    public event Action<string>? FocoPedido;

    [RelayCommand]
    public async Task BuscarAsync()
    {
        Error = null;
        var buscado = Texto.Trim();
        if (buscado.Length == 0)
        {
            return;
        }

        if (Elegida is { } actual && buscado == Rotulo(actual))
        {
            await ElegirAsync(actual); // Enter sin cambiarlo: vuelve a traer sus datos
            return;
        }

        var esta = ++ultimaBusqueda;
        var r = await cuentas.BuscarAsync(buscado);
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
        foreach (var c in r.Valor!)
        {
            Coincidencias.Add(c);
        }

        switch (Coincidencias.Count)
        {
            case 0:
                Error = $"No hay nadie activo con \"{buscado}\" como código ni en el nombre. El CUIT se busca con sus 11 números.";
                break;
            case 1:
                await ElegirAsync(Coincidencias[0]);
                break;
            default:
                Coincidencia = Coincidencias[0];
                MostrarCoincidencias = true;
                FocoPedido?.Invoke("Coincidencias");
                break;
        }
    }

    public async Task ElegirAsync(CuentaElegida? cuenta = null)
    {
        cuenta ??= Coincidencia;
        MostrarCoincidencias = false;
        if (cuenta is null)
        {
            return;
        }

        Mostrar(cuenta);
        if (Cambio is not null)
        {
            await Cambio(cuenta);
        }
    }

    /// <summary>Deja a la vista el que está en uso, sin avisar; con null vacía la barra.</summary>
    public void Mostrar(CuentaElegida? cuenta)
    {
        ultimaBusqueda++;
        Elegida = cuenta;
        Texto = cuenta is null ? "" : Rotulo(cuenta);
        Error = null;
        MostrarCoincidencias = false;
    }

    /// <summary>
    /// Se fue de la barra dejando otra cosa escrita: vuelve el que está elegido, para que lo que se lee arriba sea siempre
    /// de quien son los datos de abajo.
    /// </summary>
    public void AlSalir()
    {
        if (Elegida is { } actual && !MostrarCoincidencias && Texto != Rotulo(actual))
        {
            Texto = Rotulo(actual);
            Error = null;
        }
    }

    /// <summary>Esc en la lista.</summary>
    public void Cerrar()
    {
        MostrarCoincidencias = false;
        Enfocar();
    }

    public void Enfocar() => FocoPedido?.Invoke("Texto");

    public void Limpiar() => Mostrar(null);

    private static string Rotulo(CuentaElegida cuenta) => $"{cuenta.Codigo} · {cuenta.RazonSocial}";
}
