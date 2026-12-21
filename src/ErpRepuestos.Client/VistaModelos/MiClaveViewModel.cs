using CommunityToolkit.Mvvm.ComponentModel;
using ErpRepuestos.Client.Servicios;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>
/// Cambio de clave voluntario, en una pestaña. Lo puede usar cualquier usuario, sin permisos especiales.
/// </summary>
public partial class MiClaveViewModel : PestanaViewModel
{
    public MiClaveViewModel(IClienteApi api, Sesion sesion)
        : base(Titulos.MiClave, "Cambiar la clave del usuario con el que se entró.")
    {
        Formulario = new CambioClaveViewModel(api, sesion, $"Usuario: {sesion.Usuario}. Escribí tu clave actual y la nueva.");
        Formulario.ClaveCambiada += _ =>
        {
            Formulario.ClaveActual = "";
            Formulario.ClaveNueva = "";
            Formulario.RepetirClave = "";
            Mensaje = "Clave cambiada. La próxima vez que entres usá la nueva.";
        };
        Formulario.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(CambioClaveViewModel.ClaveActual) && Formulario.ClaveActual.Length > 0)
            {
                Mensaje = null;
            }
        };
    }

    public CambioClaveViewModel Formulario { get; }

    [ObservableProperty]
    private string? mensaje;

    public Task IniciarAsync() => Formulario.CargarReglasAsync();
}
