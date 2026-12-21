using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Configuracion;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>
/// Pantalla de usuarios: listado a la izquierda y ficha a la derecha.
/// La ficha se edita solo después de "Nuevo" o "Editar", y se confirma con "Guardar".
/// </summary>
public partial class UsuariosViewModel(IApiUsuarios api)
    : PestanaViewModel(Titulos.Usuarios, "Alta, edición y baja de usuarios.")
{
    private readonly List<UsuarioDto> todos = [];

    /// <summary>Usuarios que pasan el filtro de búsqueda.</summary>
    public ObservableCollection<UsuarioDto> Usuarios { get; } = [];

    public ObservableCollection<string> Roles { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(EditarCommand), nameof(DarDeBajaCommand), nameof(ReactivarCommand),
        nameof(DesbloquearCommand), nameof(ResetearClaveCommand))]
    private UsuarioDto? seleccionado;

    [ObservableProperty]
    private string busqueda = "";

    [ObservableProperty]
    private bool mostrarInactivos;

    // Ficha
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NuevoCommand), nameof(EditarCommand), nameof(GuardarCommand),
        nameof(CancelarCommand), nameof(DarDeBajaCommand), nameof(ReactivarCommand),
        nameof(DesbloquearCommand), nameof(ResetearClaveCommand))]
    [NotifyPropertyChangedFor(nameof(SoloLectura))]
    private bool editando;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PuedeCambiarUsuario))]
    private bool esNuevo;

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

    [ObservableProperty]
    private string? mensaje;

    [ObservableProperty]
    private string? error;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GuardarCommand), nameof(ActualizarCommand))]
    private bool ocupado;

    public bool SoloLectura => !Editando;

    /// <summary>El nombre de usuario se elige al crearlo y después no cambia (lo usa la auditoría).</summary>
    public bool PuedeCambiarUsuario => EsNuevo;

    partial void OnSeleccionadoChanged(UsuarioDto? value)
    {
        if (!Editando)
        {
            MostrarEnFicha(value);
        }
    }

    partial void OnBusquedaChanged(string value) => Filtrar();

    partial void OnMostrarInactivosChanged(bool value) => Filtrar();

    [RelayCommand(CanExecute = nameof(PuedeActualizar))]
    public async Task ActualizarAsync()
    {
        Ocupado = true;
        Error = null;
        try
        {
            var roles = await api.ListarRolesAsync();
            var usuarios = await api.ListarUsuariosAsync();
            if (!roles.Correcto || !usuarios.Correcto)
            {
                Error = roles.Error ?? usuarios.Error;
                return;
            }

            Roles.Clear();
            foreach (var nombre in roles.Valor!)
            {
                Roles.Add(nombre);
            }

            todos.Clear();
            todos.AddRange(usuarios.Valor!);
            Filtrar();
        }
        finally
        {
            Ocupado = false;
        }
    }

    private bool PuedeActualizar() => !Ocupado;

    [RelayCommand(CanExecute = nameof(NoEditando))]
    private void Nuevo()
    {
        Seleccionado = null;
        EsNuevo = true;
        Usuario = "";
        NombreCompleto = "";
        Rol = Roles.FirstOrDefault(r => r == "Vendedor") ?? Roles.FirstOrDefault();
        ClaveInicial = "";
        TopeDescuento = null;
        Comision = null;
        EsVendedor = false;
        CodigoVendedor = null;
        Mensaje = null;
        Error = null;
        Editando = true;
    }

    [RelayCommand(CanExecute = nameof(PuedeEditar))]
    private void Editar()
    {
        EsNuevo = false;
        Mensaje = null;
        Error = null;
        Editando = true;
    }

    private bool PuedeEditar() => !Editando && Seleccionado is not null;

    private bool NoEditando() => !Editando;

    [RelayCommand(CanExecute = nameof(PuedeGuardar))]
    private async Task GuardarAsync()
    {
        Error = null;
        if (string.IsNullOrWhiteSpace(NombreCompleto) || Rol is null || (EsNuevo && string.IsNullOrWhiteSpace(Usuario)))
        {
            Error = "Completá usuario, nombre y rol.";
            return;
        }

        if (EsNuevo && ClaveInicial.Length == 0)
        {
            Error = "Indicá una clave inicial. El usuario la va a cambiar al entrar por primera vez.";
            return;
        }

        Ocupado = true;
        try
        {
            var resultado = EsNuevo
                ? await api.CrearUsuarioAsync(new CrearUsuarioDto(Usuario.Trim(), NombreCompleto.Trim(), Rol, ClaveInicial, TopeDescuento, Comision, EsVendedor))
                : await api.EditarUsuarioAsync(Seleccionado!.Id, new EditarUsuarioDto(NombreCompleto.Trim(), Rol, TopeDescuento, Comision, EsVendedor));

            if (!resultado.Correcto)
            {
                Error = resultado.Error;
                return;
            }

            Editando = false;
            EsNuevo = false;
            ClaveInicial = "";
            Reemplazar(resultado.Valor!);
            Mensaje = "Usuario guardado.";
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

    [RelayCommand(CanExecute = nameof(PuedeDarDeBaja))]
    private Task DarDeBajaAsync() => Accion(api.DarDeBajaUsuarioAsync(Seleccionado!.Id), "Usuario dado de baja.");

    private bool PuedeDarDeBaja() => !Editando && Seleccionado is { Activo: true };

    [RelayCommand(CanExecute = nameof(PuedeReactivar))]
    private Task ReactivarAsync() => Accion(api.ReactivarUsuarioAsync(Seleccionado!.Id), "Usuario reactivado.");

    private bool PuedeReactivar() => !Editando && Seleccionado is { Activo: false };

    [RelayCommand(CanExecute = nameof(PuedeDesbloquear))]
    private Task DesbloquearAsync() => Accion(api.DesbloquearUsuarioAsync(Seleccionado!.Id), "Usuario desbloqueado.");

    private bool PuedeDesbloquear() => !Editando && Seleccionado is { Bloqueado: true };

    [RelayCommand(CanExecute = nameof(PuedeResetearClave))]
    private async Task ResetearClaveAsync()
    {
        await Accion(api.ResetearClaveAsync(Seleccionado!.Id, ClaveReseteo),
            "Clave reseteada. El usuario la va a tener que cambiar al entrar.");
        if (Error is null)
        {
            ClaveReseteo = "";
        }
    }

    private bool PuedeResetearClave() => !Editando && Seleccionado is not null && ClaveReseteo.Length > 0;

    private async Task Accion(Task<ResultadoApi<UsuarioDto>> pedido, string mensajeOk)
    {
        Mensaje = null;
        Error = null;
        Ocupado = true;
        try
        {
            var resultado = await pedido;
            if (resultado.Correcto)
            {
                Reemplazar(resultado.Valor!);
                Mensaje = mensajeOk;
            }
            else
            {
                Error = resultado.Error;
            }
        }
        finally
        {
            Ocupado = false;
        }
    }

    /// <summary>Actualiza (o agrega) un usuario en la lista sin volver a pedir todo al servidor.</summary>
    private void Reemplazar(UsuarioDto actualizado)
    {
        var indice = todos.FindIndex(u => u.Id == actualizado.Id);
        if (indice >= 0)
        {
            todos[indice] = actualizado;
        }
        else
        {
            todos.Add(actualizado);
        }

        Filtrar();
        Seleccionado = Usuarios.FirstOrDefault(u => u.Id == actualizado.Id);
        MostrarEnFicha(actualizado);
    }

    private void Filtrar()
    {
        var idSeleccionado = Seleccionado?.Id;
        var texto = Busqueda.Trim();
        var filtrados = todos
            .Where(u => MostrarInactivos || u.Activo)
            .Where(u => texto.Length == 0
                || u.Usuario.Contains(texto, StringComparison.CurrentCultureIgnoreCase)
                || u.NombreCompleto.Contains(texto, StringComparison.CurrentCultureIgnoreCase))
            .OrderBy(u => u.Usuario, StringComparer.CurrentCultureIgnoreCase);

        Usuarios.Clear();
        foreach (var u in filtrados)
        {
            Usuarios.Add(u);
        }

        Seleccionado = Usuarios.FirstOrDefault(u => u.Id == idSeleccionado);
    }

    private void MostrarEnFicha(UsuarioDto? u)
    {
        Usuario = u?.Usuario ?? "";
        NombreCompleto = u?.NombreCompleto ?? "";
        Rol = u?.Rol;
        TopeDescuento = u?.TopeDescuento;
        Comision = u?.Comision;
        EsVendedor = u?.EsVendedor ?? false;
        CodigoVendedor = u?.CodigoVendedor;
    }
}
