using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Ventas;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>
/// Claves fijas de los modos negro (presupuesto) y gris (solo consulta). Las usa cualquiera con Ctrl+2;
/// acá solo se cargan o cambian. No se muestran nunca: se guardan cifradas.
/// </summary>
public partial class ClavesModoViewModel(IApiVentas api) : PestanaViewModel(Titulos.ClavesModo, "Claves para cambiar de modo con Ctrl+2.")
{
    [ObservableProperty]
    private string claveNegro = "";

    [ObservableProperty]
    private string claveGris = "";

    [ObservableProperty]
    private string estado = "";

    [ObservableProperty]
    private string? error;

    [ObservableProperty]
    private string? mensaje;

    public async Task IniciarAsync()
    {
        var r = await api.EstadoClavesModoAsync();
        if (r.Correcto)
        {
            MostrarEstado(r.Valor!);
        }
        else
        {
            Error = r.Error;
        }
    }

    [RelayCommand]
    private async Task GuardarAsync()
    {
        Error = null;
        Mensaje = null;
        if (ClaveNegro.Length == 0 && ClaveGris.Length == 0)
        {
            Error = "Escribí al menos una clave. La que quede vacía no cambia.";
            return;
        }

        var r = await api.GuardarClavesModoAsync(new ClavesModoDto(
            ClaveNegro.Length > 0 ? ClaveNegro : null, ClaveGris.Length > 0 ? ClaveGris : null));
        if (!r.Correcto)
        {
            Error = r.Error;
            return;
        }

        ClaveNegro = "";
        ClaveGris = "";
        MostrarEstado(r.Valor!);
        Mensaje = "Claves guardadas.";
    }

    private void MostrarEstado(EstadoClavesModoDto e) =>
        Estado = $"Negro (presupuesto): {(e.NegroConfigurado ? "cargada" : "sin cargar")}. Gris (consulta): {(e.GrisConfigurado ? "cargada" : "sin cargar")}.";
}
