using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Configuracion;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Un permiso con su casilla, en la ficha del rol.</summary>
public partial class PermisoMarcable(PermisoDto permiso) : ObservableObject
{
    public string Codigo { get; } = permiso.Codigo;

    public string Descripcion { get; } = permiso.Descripcion;

    [ObservableProperty]
    private bool marcado;
}

/// <summary>Permisos de un módulo (Ventas, Stock...), para mostrarlos agrupados.</summary>
public sealed record GrupoPermisos(string Modulo, IReadOnlyList<PermisoMarcable> Permisos);

/// <summary>
/// Pantalla de roles: listado a la izquierda y, a la derecha, el nombre y los permisos agrupados por módulo.
/// El rol Administrador se muestra pero no se puede modificar. Un rol se borra de verdad: no queda de baja.
/// </summary>
public partial class RolesViewModel(IApiRoles api) : ListaAbmViewModel<RolDto>(Titulos.Roles, "Roles y permisos.")
{
    public ObservableCollection<GrupoPermisos> Grupos { get; } = [];

    private IEnumerable<PermisoMarcable> TodosLosPermisos => Grupos.SelectMany(g => g.Permisos);

    [ObservableProperty]
    private string nombre = "";

    public bool EsProtegido => Seleccionado?.Protegido == true;

    protected override object Datos => new GuardarRolDto(Nombre.Trim(), TodosLosPermisos.Where(p => p.Marcado).Select(p => p.Codigo).ToList());

    protected override Guid IdDe(RolDto item) => item.Id;

    /// <summary>Los roles no quedan de baja.</summary>
    protected override bool EstaActivo(RolDto item) => true;

    protected override IEnumerable<string?> Textos(RolDto item) => [item.Nombre];

    protected override bool ElegidoProtegido => EsProtegido;

    public override string TituloFicha => EsNuevo ? "Rol nuevo" : Seleccionado?.Nombre ?? "Ficha del rol";

    public override string TextoNuevo => "Nuevo rol";

    public override string PreguntaEliminar => $"¿Eliminar el rol {Seleccionado?.Nombre}? Solo se puede si no tiene usuarios.";

    public override string AyudaBusqueda => "Buscar por nombre";

    public override bool TieneBajas => false;

    protected override void Avisar()
    {
        base.Avisar();
        OnPropertyChanged(nameof(EsProtegido));
    }

    protected override async Task<ResultadoApi<IReadOnlyList<RolDto>>> PedirAsync()
    {
        if (Grupos.Count == 0 && (await api.CatalogoDePermisosAsync()).Valor is { } catalogo)
        {
            foreach (var grupo in catalogo.GroupBy(p => p.Modulo))
            {
                Grupos.Add(new GrupoPermisos(grupo.Key, grupo.Select(p => new PermisoMarcable(p)).ToList()));
            }

            TodosLosPermisos.ToList().ForEach(Vigilar);
        }

        return await api.ListarRolesConPermisosAsync();
    }

    protected override void Restaurar()
    {
        Nombre = Seleccionado?.Nombre ?? "";
        var permisos = Seleccionado?.Permisos.ToHashSet() ?? [];
        foreach (var p in TodosLosPermisos)
        {
            p.Marcado = permisos.Contains(p.Codigo);
        }
    }

    protected override string? Revisar() =>
        Nombre.Trim().Length == 0 ? "Poné un nombre para el rol."
        : TodosLosPermisos.All(p => !p.Marcado) ? "Marcá al menos un permiso."
        : null;

    protected override async Task<Enviado> EnviarAsync()
    {
        var datos = (GuardarRolDto)Datos;
        return Listo(EsNuevo ? await api.CrearRolAsync(datos) : await api.EditarRolAsync(Seleccionado!.Id, datos),
            "Rol guardado. Los usuarios con este rol ven los cambios la próxima vez que ingresan.");
    }

    protected override async Task<Enviado> CambiarActivoAsync(bool activo)
    {
        var rol = Seleccionado!;
        return Enviado.De(await api.BorrarRolAsync(rol.Id), _ => CargarAsync(null), $"Rol \"{rol.Nombre}\" eliminado.");
    }
}
