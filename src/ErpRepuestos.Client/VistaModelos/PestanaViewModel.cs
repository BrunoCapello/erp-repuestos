using CommunityToolkit.Mvvm.ComponentModel;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Una pantalla abierta en una pestaña. Cada módulo va a heredar de esta clase.</summary>
public partial class PestanaViewModel(string titulo, string descripcion) : ObservableObject
{
    public string Titulo { get; } = titulo;

    public string Descripcion { get; } = descripcion;

    /// <summary>La pestaña de inicio queda siempre abierta.</summary>
    public bool SePuedeCerrar => Titulo != Titulos.Inicio;
}

/// <summary>Pantallas que muestran datos del modo actual (blanco, negro o gris): se cierran al cambiar de modo.</summary>
public interface IDependeDelModo;
