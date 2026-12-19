using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Articulos;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Cotización del dólar comprador: se carga a mano cuando se quiere cambiar, y queda el historial.</summary>
public partial class CotizacionViewModel(IApiArticulos api)
    : PestanaViewModel(Titulos.Cotizacion, "Cotización del dólar.")
{
    public ObservableCollection<CotizacionDto> Historial { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HayVigente))]
    private CotizacionDto? vigente;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GuardarCommand))]
    private decimal? nuevoValor;

    [ObservableProperty]
    private string? mensaje;

    [ObservableProperty]
    private string? error;

    public bool HayVigente => Vigente is not null;

    public async Task IniciarAsync()
    {
        var historial = await api.HistorialCotizacionAsync();
        Error = historial.Error;
        Historial.Clear();
        foreach (var c in historial.Valor ?? [])
        {
            Historial.Add(c);
        }

        Vigente = Historial.FirstOrDefault();
    }

    [RelayCommand(CanExecute = nameof(PuedeGuardar))]
    private async Task GuardarAsync()
    {
        Mensaje = null;
        var resultado = await api.RegistrarCotizacionAsync(NuevoValor!.Value);
        Error = resultado.Error;
        if (!resultado.Correcto)
        {
            return;
        }

        Historial.Insert(0, resultado.Valor!);
        Vigente = resultado.Valor;
        NuevoValor = null;
        Mensaje = "Cotización actualizada. Los precios de los artículos en dólares ya usan el valor nuevo.";
    }

    private bool PuedeGuardar() => NuevoValor is > 0;
}
