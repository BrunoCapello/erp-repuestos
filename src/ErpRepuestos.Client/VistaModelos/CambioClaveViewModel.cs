using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>
/// Cambio de clave: obligatorio al entrar (primer ingreso o clave reseteada por el administrador)
/// o voluntario desde la ventana principal, con otro <paramref name="mensaje"/>.
/// </summary>
public partial class CambioClaveViewModel(IClienteApi api, Sesion sesion, string? mensaje = null) : ObservableObject
{
    public event Action<Sesion>? ClaveCambiada;

    public string Mensaje { get; } =
        mensaje ?? $"Hola, {sesion.NombreCompleto}. Antes de seguir tenés que elegir una clave nueva.";

    /// <summary>Reglas de la clave que manda el servidor (se cargan al abrir la ventana).</summary>
    [ObservableProperty]
    private string? reglas;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CambiarCommand))]
    private string claveActual = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CambiarCommand))]
    private string claveNueva = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CambiarCommand))]
    private string repetirClave = "";

    [ObservableProperty]
    private string? error;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CambiarCommand))]
    private bool ocupado;

    public async Task CargarReglasAsync() => Reglas = await api.ObtenerReglasClaveAsync();

    private bool PuedeCambiar() =>
        !Ocupado && ClaveActual.Length > 0 && ClaveNueva.Length > 0 && RepetirClave.Length > 0;

    [RelayCommand(CanExecute = nameof(PuedeCambiar))]
    private async Task CambiarAsync()
    {
        if (ClaveNueva != RepetirClave)
        {
            Error = "La clave nueva y la repetición no coinciden.";
            return;
        }

        if (ClaveNueva == ClaveActual)
        {
            Error = "La clave nueva tiene que ser distinta de la actual.";
            return;
        }

        Ocupado = true;
        Error = null;
        try
        {
            var resultado = await api.CambiarClaveAsync(ClaveActual, ClaveNueva);
            if (resultado.Correcto)
            {
                ClaveCambiada?.Invoke(resultado.Valor!);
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
}
