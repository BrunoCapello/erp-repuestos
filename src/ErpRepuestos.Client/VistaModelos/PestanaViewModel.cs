using CommunityToolkit.Mvvm.ComponentModel;
using ErpRepuestos.Client.Impresion;
using ErpRepuestos.Client.Servicios;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Una pantalla abierta en una pestaña. Cada módulo va a heredar de esta clase.</summary>
public partial class PestanaViewModel(string titulo, string descripcion) : ObservableObject
{
    public string Titulo { get; } = titulo;

    public string Descripcion { get; } = descripcion;

    /// <summary>La pestaña de inicio queda siempre abierta.</summary>
    public bool SePuedeCerrar => Titulo != Titulos.Inicio;

    /// <summary>La ventana abre la vista preliminar de ese comprobante.</summary>
    public event Action<ClaseImpreso, Guid>? ImpresionPedida;

    protected void PedirImpresion(ClaseImpreso clase, Guid id) => ImpresionPedida?.Invoke(clase, id);

    /// <summary>Lo mismo, con algo que la pantalla ya armó.</summary>
    public event Action<IDocumentoImprimible>? DocumentoPedido;

    protected void PedirImpresion(IDocumentoImprimible documento) => DocumentoPedido?.Invoke(documento);
}

/// <summary>Pantallas que muestran datos del modo actual (blanco, negro o gris): se cierran al cambiar de modo.</summary>
public interface IDependeDelModo;

/// <summary>Una pantalla que en este modo no se puede usar: solo muestra el aviso.</summary>
public sealed class AvisoModoViewModel(string titulo, string aviso) : PestanaViewModel(titulo, aviso), IDependeDelModo;
