using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using ErpRepuestos.Client.Servicios;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Un ABM de pocas filas: se traen todas y se busca acá, sin volver al servidor.</summary>
public abstract partial class ListaAbmViewModel<T>(string titulo, string descripcion, bool puedeEditar = true) : AbmViewModel(titulo, descripcion, puedeEditar)
    where T : class
{
    private IReadOnlyList<T> todos = [];
    private Guid? ultimo;

    /// <summary>Los que pasan la búsqueda.</summary>
    public ObservableCollection<T> Items { get; } = [];

    [ObservableProperty]
    private T? seleccionado;

    protected override bool HayElegido => Seleccionado is not null;

    protected override bool ElegidoActivo => Seleccionado is { } s && EstaActivo(s);

    protected abstract Guid IdDe(T item);

    protected abstract bool EstaActivo(T item);

    /// <summary>Los textos en los que se busca.</summary>
    protected abstract IEnumerable<string?> Textos(T item);

    /// <summary>Todos, también los dados de baja.</summary>
    protected abstract Task<ResultadoApi<IReadOnlyList<T>>> PedirAsync();

    public Task IniciarAsync() => ActualizarAsync();

    partial void OnSeleccionadoChanged(T? value)
    {
        ultimo = value is null ? ultimo : IdDe(value);
        if (!Editando)
        {
            Cargar(Restaurar);
        }
    }

    protected override Task RecargarAsync() => CargarAsync(Seleccionado is { } s ? IdDe(s) : null);

    protected async Task CargarAsync(Guid? elegir)
    {
        var r = await PedirAsync();
        Error = r.Error;
        todos = r.Valor ?? todos;
        Mostrar(elegir);
    }

    protected override void Filtrado() => Mostrar(Seleccionado is { } s ? IdDe(s) : null);

    protected override void VolverALaLista() => Seleccionado = Items.FirstOrDefault(i => IdDe(i) == ultimo) ?? Items.FirstOrDefault();

    private void Mostrar(Guid? elegir) => Cargar(() =>
    {
        var texto = Busqueda.Trim();
        Items.Clear();
        foreach (var item in todos.Where(i => (MostrarInactivos || EstaActivo(i))
            && (texto.Length == 0 || Textos(i).Any(t => t?.Contains(texto, StringComparison.CurrentCultureIgnoreCase) == true))))
        {
            Items.Add(item);
        }

        Seleccionado = Items.FirstOrDefault(i => IdDe(i) == elegir) ?? Items.FirstOrDefault();
        Restaurar();
    });

    protected override void Vaciar()
    {
        Seleccionado = null;
        Restaurar();
    }

    /// <summary>Lo que respondió el servidor; la lista se vuelve a pedir, porque a veces cambian también otras filas (el principal, el de por defecto).</summary>
    protected Enviado Listo(ResultadoApi<T> r, string mensaje) => Enviado.De(r, v => CargarAsync(IdDe(v)), mensaje);
}
