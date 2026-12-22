using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>
/// Elegir un cliente o proveedor como en la factura: el código y Enter, o parte de la razón social y Enter; si hay
/// varias coincidencias se despliega la lista.
/// </summary>
public sealed partial class BuscadorCuentaViewModel(IBuscadorCuentas cuentas) : ObservableObject
{
    [ObservableProperty]
    private string codigo = "";

    [ObservableProperty]
    private string razonSocial = "";

    [ObservableProperty]
    private CuentaElegida? elegida;

    public ObservableCollection<CuentaElegida> Coincidencias { get; } = [];

    [ObservableProperty]
    private CuentaElegida? coincidencia;

    [ObservableProperty]
    private bool mostrarCoincidencias;

    [ObservableProperty]
    private string? error;

    /// <summary>Se eligió uno: la pantalla carga sus datos.</summary>
    public event Func<CuentaElegida, Task>? Cambio;

    /// <summary>Pide el foco: "RazonSocial" o "Coincidencias".</summary>
    public event Action<string>? FocoPedido;

    [RelayCommand]
    public async Task BuscarCodigoAsync()
    {
        Error = null;
        if (Codigo.Trim().Length == 0)
        {
            FocoPedido?.Invoke("RazonSocial");
            return;
        }

        var r = await cuentas.PorCodigoAsync(Codigo);
        if (!r.Correcto)
        {
            Error = r.Error;
        }
        else if (r.Valor is null)
        {
            Error = $"No hay nadie con el código {Codigo.Trim()}. Con Tab buscás por razón social.";
        }
        else
        {
            await ElegirAsync(r.Valor);
        }
    }

    [RelayCommand]
    public async Task BuscarTextoAsync()
    {
        Error = null;
        if (RazonSocial.Trim().Length < 2)
        {
            Error = "Escribí al menos 2 letras de la razón social.";
            return;
        }

        var r = await cuentas.PorTextoAsync(RazonSocial.Trim());
        if (!r.Correcto)
        {
            Error = r.Error;
            return;
        }

        Coincidencias.Clear();
        foreach (var c in r.Valor!)
        {
            Coincidencias.Add(c);
        }

        switch (Coincidencias.Count)
        {
            case 0:
                Error = $"Nadie coincide con \"{RazonSocial.Trim()}\".";
                break;
            case 1:
                await ElegirAsync(Coincidencias[0]);
                break;
            default:
                Coincidencia = Coincidencias[0];
                MostrarCoincidencias = true;
                FocoPedido?.Invoke("Coincidencias");
                break;
        }
    }

    public void Limpiar()
    {
        Elegida = null;
        Codigo = RazonSocial = "";
        Error = null;
    }

    public async Task ElegirAsync(CuentaElegida? cuenta = null)
    {
        cuenta ??= Coincidencia;
        MostrarCoincidencias = false;
        if (cuenta is null)
        {
            return;
        }

        Elegida = cuenta;
        Codigo = cuenta.Codigo;
        RazonSocial = cuenta.RazonSocial;
        if (Cambio is not null)
        {
            await Cambio(cuenta);
        }
    }
}
