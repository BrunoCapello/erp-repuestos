using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Articulos;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Una de las tres listas (rubros, familias o marcas) con su alta, renombre y baja.</summary>
public partial class ListaClasificacion(IApiArticulos api, string tipo, string titulo) : ObservableObject
{
    public string Titulo { get; } = titulo;

    public ObservableCollection<ClasificacionDto> Items { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RenombrarCommand), nameof(DarDeBajaCommand), nameof(ReactivarCommand))]
    private ClasificacionDto? seleccionado;

    /// <summary>Texto del cuadro: nombre nuevo, o el nuevo nombre del seleccionado.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AgregarCommand), nameof(RenombrarCommand))]
    private string nombre = "";

    [ObservableProperty]
    private string? error;

    partial void OnSeleccionadoChanged(ClasificacionDto? value) => Nombre = value?.Nombre ?? "";

    public async Task CargarAsync()
    {
        var resultado = await api.ListarClasificacionAsync(tipo, inactivos: true);
        Error = resultado.Error;
        Items.Clear();
        foreach (var c in resultado.Valor ?? [])
        {
            Items.Add(c);
        }
    }

    [RelayCommand(CanExecute = nameof(HayNombre))]
    private async Task AgregarAsync()
    {
        var resultado = await api.CrearClasificacionAsync(tipo, Nombre);
        if (Aplicar(resultado))
        {
            Seleccionado = null;
            Nombre = "";
        }
    }

    [RelayCommand(CanExecute = nameof(PuedeRenombrar))]
    private async Task RenombrarAsync() => Aplicar(await api.RenombrarClasificacionAsync(tipo, Seleccionado!.Id, Nombre));

    [RelayCommand(CanExecute = nameof(PuedeDarDeBaja))]
    private async Task DarDeBajaAsync() => Aplicar(await api.CambiarActivoClasificacionAsync(tipo, Seleccionado!.Id, false));

    [RelayCommand(CanExecute = nameof(PuedeReactivar))]
    private async Task ReactivarAsync() => Aplicar(await api.CambiarActivoClasificacionAsync(tipo, Seleccionado!.Id, true));

    private bool HayNombre() => Nombre.Trim().Length > 0;

    private bool PuedeRenombrar() => Seleccionado is not null && HayNombre() && Nombre.Trim() != Seleccionado.Nombre;

    private bool PuedeDarDeBaja() => Seleccionado is { Activo: true };

    private bool PuedeReactivar() => Seleccionado is { Activo: false };

    private bool Aplicar(ResultadoApi<ClasificacionDto> resultado)
    {
        Error = resultado.Error;
        if (!resultado.Correcto)
        {
            return false;
        }

        var c = resultado.Valor!;
        var existente = Items.FirstOrDefault(x => x.Id == c.Id);
        if (existente is not null)
        {
            Items[Items.IndexOf(existente)] = c;
            Seleccionado = c;
        }
        else
        {
            var posicion = Items.TakeWhile(x => string.Compare(x.Nombre, c.Nombre, StringComparison.CurrentCultureIgnoreCase) < 0).Count();
            Items.Insert(posicion, c);
        }

        return true;
    }
}

/// <summary>Pantalla con las tres listas que clasifican artículos.</summary>
public sealed class ClasificacionesViewModel : PestanaViewModel
{
    public ClasificacionesViewModel(IApiArticulos api)
        : base(Titulos.Clasificaciones, "Rubros, familias y marcas.")
    {
        Listas = [new(api, "rubros", "Rubros"), new(api, "familias", "Familias"), new(api, "marcas", "Marcas")];
    }

    public IReadOnlyList<ListaClasificacion> Listas { get; }

    public Task IniciarAsync() => Task.WhenAll(Listas.Select(l => l.CargarAsync()));
}
