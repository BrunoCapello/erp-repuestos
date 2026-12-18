using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>
/// Ventana principal: menú en la barra superior y pantallas en pestañas.
/// Si una pantalla ya está abierta, se selecciona en vez de abrirla de nuevo.
/// </summary>
public partial class VentanaPrincipalViewModel : ObservableObject
{
    public VentanaPrincipalViewModel()
    {
        var inicio = new PestanaViewModel("Inicio", "Tablero: cotización del dólar, alertas de stock y pedidos web.");
        Pestanas.Add(inicio);
        PestanaSeleccionada = inicio;
    }

    public ObservableCollection<PestanaViewModel> Pestanas { get; } = [];

    [ObservableProperty]
    private PestanaViewModel? pestanaSeleccionada;

    [RelayCommand]
    private void Abrir(string titulo)
    {
        var existente = Pestanas.FirstOrDefault(p => p.Titulo == titulo);
        if (existente is null)
        {
            existente = new PestanaViewModel(titulo, "Pantalla en construcción.");
            Pestanas.Add(existente);
        }

        PestanaSeleccionada = existente;
    }

    [RelayCommand]
    private void Cerrar(PestanaViewModel pestana)
    {
        if (pestana.Titulo == "Inicio")
        {
            return;
        }

        Pestanas.Remove(pestana);
        PestanaSeleccionada ??= Pestanas.LastOrDefault();
    }
}
