using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Configuracion;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>El próximo número de un comprobante, para corregirlo.</summary>
public sealed partial class RenglonNumeracion(NumeracionDto dato) : ObservableObject
{
    public NumeracionDto Dato { get; } = dato;

    public string Nombre => Dato.Nombre;

    public string Ultimo => Dato.Ultimo == 0 ? "—" : Dato.Ultimo.ToString("00000000");

    [ObservableProperty]
    private string proximo = dato.Proximo.ToString();
}

/// <summary>El punto de venta de un circuito con su numeración.</summary>
public sealed partial class PanelPuntoVenta(IApiEmpresa api, string circuito, string titulo, string ayuda) : ObservableObject
{
    private int ultimaCarga;
    private bool mostrando;

    public string Titulo { get; } = titulo;

    public string Ayuda { get; } = ayuda;

    public ObservableCollection<RenglonNumeracion> Numeraciones { get; } = [];

    /// <summary>Al cambiarlo se muestra cómo viene la numeración en ese punto de venta.</summary>
    [ObservableProperty]
    private string numero = "";

    [ObservableProperty]
    private string? error;

    [ObservableProperty]
    private string? mensaje;

    partial void OnNumeroChanged(string value)
    {
        if (!mostrando && int.TryParse(value.Trim(), out var n) && n > 0)
        {
            _ = CargarAsync(n);
        }
    }

    public async Task CargarAsync(int? punto = null)
    {
        var carga = ++ultimaCarga;
        var r = await api.PuntoVentaAsync(circuito, punto);
        if (carga != ultimaCarga)
        {
            return; // mientras tanto se escribió otro número
        }

        Mensaje = null;
        Error = r.Error;
        if (r.Correcto)
        {
            Mostrar(r.Valor!);
        }
    }

    [RelayCommand]
    public async Task GuardarAsync()
    {
        Mensaje = null;
        if (!int.TryParse(Numero.Trim(), out var punto))
        {
            Error = "El punto de venta tiene que ser un número.";
            return;
        }

        var proximos = new List<ProximoNumeroDto>();
        foreach (var n in Numeraciones)
        {
            if (!long.TryParse(n.Proximo.Trim(), out var proximo))
            {
                Error = $"{n.Nombre}: el próximo número tiene que ser un número.";
                return;
            }

            // Solo los corregidos: si mientras tanto salió otro comprobante, los demás no se pisan.
            if (proximo != n.Dato.Proximo)
            {
                proximos.Add(new ProximoNumeroDto(n.Dato.Tipo, n.Dato.Letra, proximo));
            }
        }

        ultimaCarga++;
        var r = await api.GuardarPuntoVentaAsync(circuito, new GuardarPuntoVentaDto(punto, proximos));
        Error = r.Error;
        if (r.Correcto)
        {
            Mostrar(r.Valor!);
            Mensaje = "Guardado: los comprobantes nuevos salen con esta numeración.";
        }
    }

    private void Mostrar(PuntoVentaDto punto)
    {
        mostrando = true;
        Numero = punto.Numero.ToString();
        mostrando = false;
        Numeraciones.Clear();
        foreach (var n in punto.Numeraciones)
        {
            Numeraciones.Add(new RenglonNumeracion(n));
        }
    }
}

/// <summary>Configuración → Empresa → Puntos de venta.</summary>
public sealed class PuntosVentaViewModel(IApiEmpresa api) : PestanaViewModel(Titulos.PuntosVenta, "")
{
    public IReadOnlyList<PanelPuntoVenta> Paneles { get; } =
    [
        new(api, "Blanco", "Facturas (modo blanco)", "El punto de venta habilitado en ARCA."),
        new(api, "Negro", "Presupuestos (modo negro)", "Numeración interna: no va a ARCA."),
    ];

    public Task IniciarAsync() => Task.WhenAll(Paneles.Select(p => p.CargarAsync()));
}
