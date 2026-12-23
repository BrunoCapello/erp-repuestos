using CommunityToolkit.Mvvm.ComponentModel;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Articulos;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Una de las tres listas (rubros, familias o marcas) con su alta, cambio y baja.</summary>
public sealed partial class ListaClasificacion(IApiArticulos api, string tipo, string titulo, string uno) : ListaAbmViewModel<ClasificacionDto>(titulo, "")
{
    [ObservableProperty]
    private string nombre = "";

    protected override object Datos => Nombre.Trim();

    public override string TituloFicha => EsNuevo ? TextoNuevo : Seleccionado?.Nombre ?? Titulo;

    public override string TextoNuevo => $"Agregar {uno}";

    public override string AyudaBusqueda => "Buscar por nombre";

    protected override Guid IdDe(ClasificacionDto item) => item.Id;

    protected override bool EstaActivo(ClasificacionDto item) => item.Activo;

    protected override IEnumerable<string?> Textos(ClasificacionDto item) => [item.Nombre];

    protected override Task<ResultadoApi<IReadOnlyList<ClasificacionDto>>> PedirAsync() => api.ListarClasificacionAsync(tipo, inactivos: true);

    protected override void Restaurar() => Nombre = Seleccionado?.Nombre ?? "";

    protected override async Task<Enviado> EnviarAsync() => Listo(EsNuevo
        ? await api.CrearClasificacionAsync(tipo, Nombre)
        : await api.RenombrarClasificacionAsync(tipo, Seleccionado!.Id, Nombre), "Guardado.");

    protected override async Task<Enviado> CambiarActivoAsync(bool activo) =>
        Listo(await api.CambiarActivoClasificacionAsync(tipo, Seleccionado!.Id, activo), activo ? "Reactivado." : "Eliminado.");
}

/// <summary>Las tres listas que clasifican artículos, una solapa por lista.</summary>
public sealed class ClasificacionesViewModel(IApiArticulos api) : PestanaViewModel(Titulos.Clasificaciones, "Rubros, familias y marcas.")
{
    public IReadOnlyList<ListaClasificacion> Listas { get; } =
        [new(api, "rubros", "Rubros", "rubro"), new(api, "familias", "Familias", "familia"), new(api, "marcas", "Marcas", "marca")];

    public Task IniciarAsync() => Task.WhenAll(Listas.Select(l => l.IniciarAsync()));
}
