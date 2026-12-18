using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;

namespace ErpRepuestos.Client.VistaModelos;

public partial class LoginViewModel(IClienteApi api) : ObservableObject
{
    /// <summary>Se dispara cuando usuario y clave son correctos.</summary>
    public event Action<Sesion>? Ingreso;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(IngresarCommand))]
    private string usuario = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(IngresarCommand))]
    private string clave = "";

    [ObservableProperty]
    private string? error;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(IngresarCommand))]
    private bool ocupado;

    private bool PuedeIngresar() => !Ocupado && Usuario.Trim().Length > 0 && Clave.Length > 0;

    [RelayCommand(CanExecute = nameof(PuedeIngresar))]
    private async Task IngresarAsync()
    {
        Ocupado = true;
        Error = null;
        try
        {
            var resultado = await api.IngresarAsync(Usuario.Trim(), Clave);
            if (resultado.Correcto)
            {
                Ingreso?.Invoke(resultado.Valor!);
            }
            else
            {
                Error = resultado.Error;
                Clave = "";
            }
        }
        finally
        {
            Ocupado = false;
        }
    }
}
