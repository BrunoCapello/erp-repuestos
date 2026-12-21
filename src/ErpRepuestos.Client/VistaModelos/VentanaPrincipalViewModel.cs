using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Domain.Seguridad;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>
/// Ventana principal: menú en la barra superior y pantallas en pestañas.
/// Si una pantalla ya está abierta, se selecciona en vez de abrirla de nuevo.
/// El menú (módulos arriba, botones grandes con submenú abajo) se arma según los permisos.
/// </summary>
public partial class VentanaPrincipalViewModel : ObservableObject
{
    private readonly IApiUsuarios apiUsuarios;
    private readonly IApiRoles apiRoles;
    private readonly IApiAuditoria apiAuditoria;
    private readonly IApiArticulos apiArticulos;
    private readonly IClienteApi? apiSesion;
    private readonly IApiStock? apiStock;
    private readonly IApiClientes? apiClientes;

    /// <param name="apiSesion">Para cambiar la clave propia; sin ella el botón no se muestra.</param>
    /// <param name="apiStock">Para las pantallas de stock; sin ella quedan "en construcción".</param>
    /// <param name="apiClientes">Para el maestro de clientes; sin ella queda "en construcción".</param>
    public VentanaPrincipalViewModel(
        Sesion sesion, IApiUsuarios apiUsuarios, IApiRoles apiRoles, IApiAuditoria apiAuditoria, IApiArticulos apiArticulos,
        IClienteApi? apiSesion = null, IApiStock? apiStock = null, IApiClientes? apiClientes = null)
    {
        this.apiClientes = apiClientes;
        this.apiStock = apiStock;
        this.apiSesion = apiSesion;
        this.apiAuditoria = apiAuditoria;
        this.apiArticulos = apiArticulos;
        Sesion = sesion;
        this.apiUsuarios = apiUsuarios;
        this.apiRoles = apiRoles;
        Modulos = MenuModulos.Armar(sesion, titulo => Abrir(titulo));
        ModuloSeleccionado = Modulos.FirstOrDefault();
        var inicio = new PestanaViewModel(Titulos.Inicio, "Tablero: cotización del dólar, alertas de stock y pedidos web.");
        Pestanas.Add(inicio);
        PestanaSeleccionada = inicio;
    }

    /// <summary>Se dispara al elegir "Cerrar sesión".</summary>
    public event Action? SesionCerrada;

    public Sesion Sesion { get; }

    public string Titulo => $"ERP Repuestos — {Sesion.NombreCompleto}";

    /// <summary>Pestañas superiores del menú, ya filtradas por permisos.</summary>
    public IReadOnlyList<ModuloMenu> Modulos { get; }

    [ObservableProperty]
    private ModuloMenu? moduloSeleccionado;

    public bool PuedeCambiarClave => apiSesion is not null;

    public bool PuedeConsultarVentas => Sesion.TienePermiso(Permisos.VentasConsultar);

    public ObservableCollection<PestanaViewModel> Pestanas { get; } = [];

    [ObservableProperty]
    private PestanaViewModel? pestanaSeleccionada;

    [RelayCommand]
    private void Abrir(string titulo)
    {
        var existente = Pestanas.FirstOrDefault(p => p.Titulo == titulo);
        if (existente is null)
        {
            existente = Crear(titulo);
            Pestanas.Add(existente);
        }

        PestanaSeleccionada = existente;
    }

    /// <summary>Crea la pantalla correspondiente. Las que todavía no existen muestran un aviso.</summary>
    private PestanaViewModel Crear(string titulo)
    {
        switch (titulo)
        {
            case Titulos.Usuarios:
                var usuarios = new UsuariosViewModel(apiUsuarios);
                _ = usuarios.ActualizarAsync();
                return usuarios;
            case Titulos.Roles:
                var roles = new RolesViewModel(apiRoles);
                _ = roles.ActualizarAsync();
                return roles;
            case Titulos.Auditoria:
                var auditoria = new AuditoriaViewModel(apiAuditoria);
                _ = auditoria.IniciarAsync();
                return auditoria;
            case Titulos.Articulos:
                var articulos = new ArticulosViewModel(apiArticulos, Sesion.TienePermiso(Permisos.ArticulosEditar));
                _ = articulos.IniciarAsync();
                return articulos;
            case Titulos.Clasificaciones:
                var clasificaciones = new ClasificacionesViewModel(apiArticulos);
                _ = clasificaciones.IniciarAsync();
                return clasificaciones;
            case Titulos.Cotizacion:
                var cotizacion = new CotizacionViewModel(apiArticulos);
                _ = cotizacion.IniciarAsync();
                return cotizacion;
            case Titulos.ListasPrecios:
                var listas = new ListasPreciosViewModel(apiArticulos, Sesion.TienePermiso(Permisos.ArticulosEditar));
                _ = listas.IniciarAsync();
                return listas;
            case Titulos.ActualizacionCostos:
                var actualizacion = new ActualizacionCostosViewModel(apiArticulos);
                _ = actualizacion.IniciarAsync();
                return actualizacion;
            case Titulos.ConsultaStock when apiStock is not null:
                var consultaStock = new ConsultaStockViewModel(apiStock, apiArticulos);
                _ = consultaStock.IniciarAsync();
                return consultaStock;
            case Titulos.AjustesStock when apiStock is not null:
                var ajusteStock = new AjusteStockViewModel(apiStock, apiArticulos);
                _ = ajusteStock.IniciarAsync();
                return ajusteStock;
            case Titulos.Clientes when apiClientes is not null:
                var clientes = new ClientesViewModel(apiClientes, Sesion.TienePermiso(Permisos.ClientesEditar));
                _ = clientes.IniciarAsync();
                return clientes;
            case Titulos.MiClave when apiSesion is not null:
                var miClave = new MiClaveViewModel(apiSesion, Sesion);
                _ = miClave.IniciarAsync();
                return miClave;
            default:
                return new PestanaViewModel(titulo, "Pantalla en construcción.");
        }
    }

    /// <summary>Atajo Ctrl+F10, para todos los que pueden consultar ventas.</summary>
    [RelayCommand(CanExecute = nameof(PuedeConsultarVentas))]
    private void AbrirConsultaVentas() => Abrir("Consulta de ventas");

    [RelayCommand(CanExecute = nameof(PuedeCambiarClave))]
    private void AbrirMiClave() => Abrir(Titulos.MiClave);

    [RelayCommand]
    private void CerrarSesion() => SesionCerrada?.Invoke();

    [RelayCommand]
    private void Cerrar(PestanaViewModel pestana)
    {
        if (pestana.Titulo == Titulos.Inicio)
        {
            return;
        }

        Pestanas.Remove(pestana);
        PestanaSeleccionada ??= Pestanas.LastOrDefault();
    }
}
