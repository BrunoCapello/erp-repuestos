using CommunityToolkit.Mvvm.ComponentModel;
using ErpRepuestos.Client.Impresion;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Domain.Ventas;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Una pantalla abierta en una pestaña. Cada módulo va a heredar de esta clase.</summary>
public partial class PestanaViewModel(string titulo, string descripcion) : ObservableObject
{
    public string Titulo { get; } = titulo;

    public string Descripcion { get; } = descripcion;

    /// <summary>El modo con el que se abrió, si la pantalla depende de eso: sigue trabajando en ese modo aunque se pase a otro.</summary>
    public ModoTrabajo? ModoPropio { get; internal set; }

    /// <summary>El título, con el modo si no es blanco: puede haber dos iguales abiertas, una de cada modo.</summary>
    public string TextoPestana => ModoPropio switch
    {
        ModoTrabajo.Negro => $"{Titulo} · negro",
        ModoTrabajo.Gris => $"{Titulo} · gris",
        _ => Titulo,
    };

    /// <summary>La pestaña de inicio queda siempre abierta.</summary>
    public bool SePuedeCerrar => Titulo != Titulos.Inicio;

    /// <summary>La ventana abre la vista preliminar de ese comprobante.</summary>
    public event Action<ClaseImpreso, Guid>? ImpresionPedida;

    protected void PedirImpresion(ClaseImpreso clase, Guid id) => ImpresionPedida?.Invoke(clase, id);

    /// <summary>Lo mismo, con algo que la pantalla ya armó.</summary>
    public event Action<IDocumentoImprimible>? DocumentoPedido;

    protected void PedirImpresion(IDocumentoImprimible documento) => DocumentoPedido?.Invoke(documento);
}

/// <summary>Pantallas que muestran datos del modo actual (blanco, negro o gris): cada una queda en el modo con el que se abrió.</summary>
public interface IDependeDelModo;

/// <summary>Una pantalla que en este modo no se puede usar: solo muestra el aviso.</summary>
public sealed class AvisoModoViewModel(string titulo, string aviso) : PestanaViewModel(titulo, aviso), IDependeDelModo;
