using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Configuracion;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Pantalla de usuarios: listado a la izquierda y ficha a la derecha.</summary>
public partial class UsuariosViewModel(IApiUsuarios api) : ListaAbmViewModel<UsuarioDto>(Titulos.Usuarios, "Alta, edición y baja de usuarios.")
{
    public ObservableCollection<string> Roles { get; } = [];

    // Ficha
    [ObservableProperty]
    private string usuario = "";

    [ObservableProperty]
    private string nombreCompleto = "";

    [ObservableProperty]
    private string? rol;

    [ObservableProperty]
    private string claveInicial = "";

    [ObservableProperty]
    private decimal? topeDescuento;

    [ObservableProperty]
    private decimal? comision;

    /// <summary>Aparece en el combo Vendedor de la factura, con su código (se asigna solo al guardar).</summary>
    [ObservableProperty]
    private bool esVendedor;

    [ObservableProperty]
    private string? codigoVendedor;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ResetearClaveCommand))]
    private string claveReseteo = "";

    protected override object Datos => new EditarUsuarioDto(NombreCompleto.Trim(), Rol ?? "", TopeDescuento, Comision, EsVendedor);

    protected override Guid IdDe(UsuarioDto item) => item.Id;

    protected override bool EstaActivo(UsuarioDto item) => item.Activo;

    protected override IEnumerable<string?> Textos(UsuarioDto item) => [item.Usuario, item.NombreCompleto];

    public override string TituloFicha => EsNuevo ? "Usuario nuevo" : Seleccionado is { } u ? $"{u.Usuario} · {u.NombreCompleto}" : "Ficha del usuario";

    public override string TextoNuevo => "Nuevo usuario";

    public override string PreguntaEliminar => $"¿Eliminar el usuario {Seleccionado?.Usuario}? No va a poder entrar más. Lo que hizo queda en la auditoría y se puede reactivar.";

    public override string AyudaBusqueda => "Buscar por usuario o nombre";

    /// <summary>Solo aparece cuando se bloqueó por 5 intentos fallidos.</summary>
    public bool VeDesbloquear => !EsNuevo && Seleccionado is { Bloqueado: true };

    public bool VeResetear => !EsNuevo && Seleccionado is not null;

    protected override void Avisar()
    {
        base.Avisar();
        OnPropertyChanged(nameof(VeDesbloquear));
        OnPropertyChanged(nameof(VeResetear));
        DesbloquearCommand.NotifyCanExecuteChanged();
        ResetearClaveCommand.NotifyCanExecuteChanged();
    }

    protected override async Task<ResultadoApi<IReadOnlyList<UsuarioDto>>> PedirAsync()
    {
        if ((await api.ListarRolesAsync()).Valor is { } roles)
        {
            Roles.Clear();
            foreach (var nombre in roles)
            {
                Roles.Add(nombre);
            }
        }

        return await api.ListarUsuariosAsync();
    }

    protected override void Vaciar()
    {
        base.Vaciar();
        Rol = Roles.FirstOrDefault(r => r == "Vendedor") ?? Roles.FirstOrDefault();
    }

    protected override void Restaurar()
    {
        var u = Seleccionado;
        Usuario = u?.Usuario ?? "";
        NombreCompleto = u?.NombreCompleto ?? "";
        Rol = u?.Rol;
        TopeDescuento = u?.TopeDescuento;
        Comision = u?.Comision;
        EsVendedor = u?.EsVendedor ?? false;
        CodigoVendedor = u?.CodigoVendedor;
        ClaveInicial = ClaveReseteo = "";
    }

    protected override string? Revisar()
    {
        if (string.IsNullOrWhiteSpace(NombreCompleto) || Rol is null || (EsNuevo && string.IsNullOrWhiteSpace(Usuario)))
        {
            return "Completá usuario, nombre y rol.";
        }

        return EsNuevo && ClaveInicial.Length == 0 ? "Indicá una clave inicial. El usuario la va a cambiar al entrar por primera vez." : null;
    }

    protected override async Task<Enviado> EnviarAsync() => Listo(EsNuevo
        ? await api.CrearUsuarioAsync(new CrearUsuarioDto(Usuario.Trim(), NombreCompleto.Trim(), Rol!, ClaveInicial, TopeDescuento, Comision, EsVendedor))
        : await api.EditarUsuarioAsync(Seleccionado!.Id, (EditarUsuarioDto)Datos), "Usuario guardado.");

    protected override async Task<Enviado> CambiarActivoAsync(bool activo) => activo
        ? Listo(await api.ReactivarUsuarioAsync(Seleccionado!.Id), "Usuario reactivado.")
        : Listo(await api.DarDeBajaUsuarioAsync(Seleccionado!.Id), "Usuario eliminado.");

    [RelayCommand(CanExecute = nameof(PuedeDesbloquear))]
    private Task DesbloquearAsync()
    {
        Limpiar();
        return MandarAsync(async () => Listo(await api.DesbloquearUsuarioAsync(Seleccionado!.Id), "Usuario desbloqueado."), alGuardar: false);
    }

    private bool PuedeDesbloquear() => VeDesbloquear && !Editando && !Ocupado;

    [RelayCommand(CanExecute = nameof(PuedeResetearClave))]
    private Task ResetearClaveAsync()
    {
        Limpiar();
        return MandarAsync(async () => Listo(await api.ResetearClaveAsync(Seleccionado!.Id, ClaveReseteo),
            "Clave reseteada. El usuario la va a tener que cambiar al entrar."), alGuardar: false);
    }

    private bool PuedeResetearClave() => !Editando && !Ocupado && Seleccionado is not null && ClaveReseteo.Length > 0;
}
