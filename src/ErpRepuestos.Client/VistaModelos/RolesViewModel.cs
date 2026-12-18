using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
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
/// El rol Administrador se muestra pero no se puede modificar.
/// </summary>
public partial class RolesViewModel(IApiRoles api)
    : PestanaViewModel(Titulos.Roles, "Roles y permisos.")
{
    public ObservableCollection<RolDto> Roles { get; } = [];

    public ObservableCollection<GrupoPermisos> Grupos { get; } = [];

    private IEnumerable<PermisoMarcable> TodosLosPermisos => Grupos.SelectMany(g => g.Permisos);

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(EditarCommand), nameof(BorrarCommand))]
    [NotifyPropertyChangedFor(nameof(EsProtegido))]
    private RolDto? seleccionado;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NuevoCommand), nameof(EditarCommand), nameof(GuardarCommand),
        nameof(CancelarCommand), nameof(BorrarCommand))]
    [NotifyPropertyChangedFor(nameof(SoloLectura))]
    private bool editando;

    [ObservableProperty]
    private bool esNuevo;

    [ObservableProperty]
    private string nombre = "";

    /// <summary>Se pidió borrar y se espera la confirmación.</summary>
    [ObservableProperty]
    private bool confirmandoBorrado;

    [ObservableProperty]
    private string? mensaje;

    [ObservableProperty]
    private string? error;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GuardarCommand), nameof(ActualizarCommand))]
    private bool ocupado;

    public bool SoloLectura => !Editando;

    public bool EsProtegido => Seleccionado?.Protegido == true;

    partial void OnSeleccionadoChanged(RolDto? value)
    {
        ConfirmandoBorrado = false;
        if (!Editando)
        {
            MostrarEnFicha(value);
        }
    }

    [RelayCommand(CanExecute = nameof(NoOcupado))]
    public async Task ActualizarAsync()
    {
        Ocupado = true;
        Error = null;
        try
        {
            if (Grupos.Count == 0)
            {
                var catalogo = await api.CatalogoDePermisosAsync();
                if (!catalogo.Correcto)
                {
                    Error = catalogo.Error;
                    return;
                }

                foreach (var grupo in catalogo.Valor!.GroupBy(p => p.Modulo))
                {
                    Grupos.Add(new GrupoPermisos(grupo.Key, grupo.Select(p => new PermisoMarcable(p)).ToList()));
                }
            }

            var roles = await api.ListarRolesConPermisosAsync();
            if (!roles.Correcto)
            {
                Error = roles.Error;
                return;
            }

            var id = Seleccionado?.Id;
            Roles.Clear();
            foreach (var rol in roles.Valor!)
            {
                Roles.Add(rol);
            }

            Seleccionado = Roles.FirstOrDefault(r => r.Id == id) ?? Roles.FirstOrDefault();
            MostrarEnFicha(Seleccionado);
        }
        finally
        {
            Ocupado = false;
        }
    }

    private bool NoOcupado() => !Ocupado;

    [RelayCommand(CanExecute = nameof(NoEditando))]
    private void Nuevo()
    {
        Seleccionado = null;
        EsNuevo = true;
        Nombre = "";
        foreach (var p in TodosLosPermisos)
        {
            p.Marcado = false;
        }

        Limpiar();
        Editando = true;
    }

    private bool NoEditando() => !Editando;

    [RelayCommand(CanExecute = nameof(PuedeEditar))]
    private void Editar()
    {
        EsNuevo = false;
        Limpiar();
        Editando = true;
    }

    private bool PuedeEditar() => !Editando && Seleccionado is { Protegido: false };

    [RelayCommand(CanExecute = nameof(PuedeGuardar))]
    private async Task GuardarAsync()
    {
        Error = null;
        var marcados = TodosLosPermisos.Where(p => p.Marcado).Select(p => p.Codigo).ToList();
        if (Nombre.Trim().Length == 0)
        {
            Error = "Poné un nombre para el rol.";
            return;
        }

        if (marcados.Count == 0)
        {
            Error = "Marcá al menos un permiso.";
            return;
        }

        Ocupado = true;
        try
        {
            var datos = new GuardarRolDto(Nombre.Trim(), marcados);
            var resultado = EsNuevo ? await api.CrearRolAsync(datos) : await api.EditarRolAsync(Seleccionado!.Id, datos);
            if (!resultado.Correcto)
            {
                Error = resultado.Error;
                return;
            }

            Editando = false;
            EsNuevo = false;
            Reemplazar(resultado.Valor!);
            Mensaje = "Rol guardado. Los usuarios con este rol ven los cambios la próxima vez que ingresan.";
        }
        finally
        {
            Ocupado = false;
        }
    }

    private bool PuedeGuardar() => Editando && !Ocupado;

    [RelayCommand(CanExecute = nameof(EstaEditando))]
    private void Cancelar()
    {
        Editando = false;
        EsNuevo = false;
        Error = null;
        MostrarEnFicha(Seleccionado);
    }

    private bool EstaEditando() => Editando;

    /// <summary>Primer clic: pide confirmación. Segundo (en "Sí, borrar"): borra.</summary>
    [RelayCommand(CanExecute = nameof(PuedeBorrar))]
    private void Borrar()
    {
        Limpiar();
        ConfirmandoBorrado = true;
    }

    private bool PuedeBorrar() => !Editando && Seleccionado is { Protegido: false };

    [RelayCommand]
    private void NoBorrar() => ConfirmandoBorrado = false;

    [RelayCommand]
    private async Task ConfirmarBorradoAsync()
    {
        if (Seleccionado is not { } rol)
        {
            return;
        }

        ConfirmandoBorrado = false;
        Ocupado = true;
        try
        {
            var resultado = await api.BorrarRolAsync(rol.Id);
            if (!resultado.Correcto)
            {
                Error = resultado.Error;
                return;
            }

            Roles.Remove(rol);
            Seleccionado = Roles.FirstOrDefault();
            Mensaje = $"Rol \"{rol.Nombre}\" borrado.";
        }
        finally
        {
            Ocupado = false;
        }
    }

    private void Reemplazar(RolDto rol)
    {
        var existente = Roles.FirstOrDefault(r => r.Id == rol.Id);
        if (existente is not null)
        {
            Roles[Roles.IndexOf(existente)] = rol;
        }
        else
        {
            Roles.Add(rol);
        }

        Seleccionado = rol;
        MostrarEnFicha(rol);
    }

    private void Limpiar()
    {
        Mensaje = null;
        Error = null;
    }

    private void MostrarEnFicha(RolDto? rol)
    {
        Nombre = rol?.Nombre ?? "";
        var permisos = rol?.Permisos.ToHashSet() ?? [];
        foreach (var p in TodosLosPermisos)
        {
            p.Marcado = permisos.Contains(p.Codigo);
        }
    }
}
