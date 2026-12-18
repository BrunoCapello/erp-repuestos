using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Domain.Seguridad;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>
/// Ventana principal: menú en la barra superior y pantallas en pestañas.
/// Si una pantalla ya está abierta, se selecciona en vez de abrirla de nuevo.
/// Cada menú se muestra solo si el usuario tiene el permiso correspondiente.
/// </summary>
public partial class VentanaPrincipalViewModel : ObservableObject
{
    public VentanaPrincipalViewModel(Sesion sesion)
    {
        Sesion = sesion;
        var inicio = new PestanaViewModel("Inicio", "Tablero: cotización del dólar, alertas de stock y pedidos web.");
        Pestanas.Add(inicio);
        PestanaSeleccionada = inicio;
    }

    /// <summary>Se dispara al elegir "Cerrar sesión".</summary>
    public event Action? SesionCerrada;

    public Sesion Sesion { get; }

    public string Titulo => $"ERP Repuestos — {Sesion.NombreCompleto}";

    public bool VerVentas => Sesion.TienePermiso(Permisos.VentasConsultar);

    public bool VerMaestros => Sesion.TienePermiso(Permisos.ArticulosVer) || Sesion.TienePermiso(Permisos.ClientesVer);

    public bool VerStock => Sesion.TienePermiso(Permisos.ArticulosVer);

    public bool VerAjustesStock => Sesion.TienePermiso(Permisos.StockAjustar);

    // Compras y Caja todavía no tienen permisos propios: por ahora solo el administrador.
    public bool VerAdministracion => Sesion.TieneRol(RolesPredefinidos.Administrador);

    public bool VerConfiguracion =>
        Sesion.TienePermiso(Permisos.ConfiguracionUsuarios) || Sesion.TienePermiso(Permisos.ConfiguracionRoles);

    public ObservableCollection<PestanaViewModel> Pestanas { get; } = [];

    [ObservableProperty]
    private PestanaViewModel? pestanaSeleccionada;

    [RelayCommand]
    private void Abrir(string titulo)
    {
        var existente = Pestanas.FirstOrDefault(p => p.Titulo == titulo);
        if (existente is null)
        {
            existente = new PestanaViewModel(titulo, "Pantalla en construcción.");
            Pestanas.Add(existente);
        }

        PestanaSeleccionada = existente;
    }

    [RelayCommand]
    private void CerrarSesion() => SesionCerrada?.Invoke();

    [RelayCommand]
    private void Cerrar(PestanaViewModel pestana)
    {
        if (pestana.Titulo == "Inicio")
        {
            return;
        }

        Pestanas.Remove(pestana);
        PestanaSeleccionada ??= Pestanas.LastOrDefault();
    }
}
