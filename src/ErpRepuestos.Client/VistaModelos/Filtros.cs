using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>
/// Un filtro de texto con "Todos" al lado: al escribir se destilda, al borrar lo escrito se vuelve a tildar,
/// y tildarlo borra lo escrito.
/// </summary>
public partial class FiltroCampo : ObservableObject
{
    [ObservableProperty]
    private string texto = "";

    [ObservableProperty]
    private bool todos = true;

    /// <summary>El texto sin espacios de más, o null si no filtra.</summary>
    public string? Valor => Todos || string.IsNullOrWhiteSpace(Texto) ? null : Texto.Trim();

    partial void OnTextoChanged(string value) => Todos = string.IsNullOrWhiteSpace(value);

    partial void OnTodosChanged(bool value)
    {
        if (value && Texto.Length > 0)
        {
            Texto = "";
        }
    }
}

/// <summary>
/// Filtro por una clasificación (marca, rubro, familia): se escribe el nombre y se despliegan
/// las opciones que empiezan con esas letras. Filtra cuando lo escrito coincide con una opción.
/// </summary>
public partial class FiltroLista(string nombre) : FiltroCampo
{
    /// <summary>"marca", "rubro"... para los mensajes.</summary>
    public string Nombre { get; } = nombre;

    public ObservableCollection<Opcion> Opciones { get; } = [];

    public ObservableCollection<string> Nombres { get; } = [];

    /// <summary>La opción que coincide con lo escrito (sin importar mayúsculas), o null.</summary>
    public Guid? Id => Valor is { } v
        ? Opciones.FirstOrDefault(o => string.Equals(o.Nombre, v, StringComparison.CurrentCultureIgnoreCase))?.Id
        : null;

    /// <summary>Hay algo escrito que no es ninguna opción.</summary>
    public bool Invalido => Valor is not null && Id is null;

    public void Cargar(IEnumerable<Opcion> opciones)
    {
        Opciones.Clear();
        Nombres.Clear();
        foreach (var o in opciones)
        {
            Opciones.Add(o);
            Nombres.Add(o.Nombre);
        }
    }
}

/// <summary>Un rango (códigos o fechas) con un solo "Todos": tildarlo vacía los dos extremos.</summary>
public partial class FiltroRango<T> : ObservableObject
{
    [ObservableProperty]
    private T? desde;

    [ObservableProperty]
    private T? hasta;

    [ObservableProperty]
    private bool todos = true;

    private bool limpiando;

    public bool Vacio() => Todos || (Vacio(Desde) && Vacio(Hasta));

    partial void OnDesdeChanged(T? value) => Actualizar();

    partial void OnHastaChanged(T? value) => Actualizar();

    partial void OnTodosChanged(bool value)
    {
        if (value)
        {
            limpiando = true;
            Desde = default;
            Hasta = default;
            limpiando = false;
        }
    }

    private void Actualizar()
    {
        if (!limpiando)
        {
            Todos = Vacio(Desde) && Vacio(Hasta);
        }
    }

    private static bool Vacio(T? valor) => valor is null || (valor is string s && string.IsNullOrWhiteSpace(s));
}
