using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Configuracion;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Configuración → Empresa → Depósitos: dónde se guarda la mercadería.</summary>
public sealed partial class DepositosViewModel(IApiEmpresa api) : PestanaViewModel(Titulos.Depositos, "")
{
    public ObservableCollection<DepositoFichaDto> Depositos { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TituloFicha), nameof(TextoActivo), nameof(HayElegido))]
    private DepositoFichaDto? elegido;

    [ObservableProperty]
    private string nombre = "";

    [ObservableProperty]
    private string? direccion;

    [ObservableProperty]
    private bool principal;

    [ObservableProperty]
    private string? error;

    [ObservableProperty]
    private string? mensaje;

    public bool HayElegido => Elegido is not null;

    public string TituloFicha => Elegido?.Nombre ?? "Depósito nuevo";

    public string TextoActivo => Elegido is { Activo: false } ? "Reactivar" : "Dar de baja";

    partial void OnElegidoChanged(DepositoFichaDto? value)
    {
        Nombre = value?.Nombre ?? "";
        Direccion = value?.Direccion;
        Principal = value?.Principal ?? false;
        Error = Mensaje = null;
    }

    public async Task IniciarAsync()
    {
        await CargarAsync(null);
        Elegido = Depositos.FirstOrDefault();
    }

    [RelayCommand]
    public void Nuevo() => Elegido = null;

    [RelayCommand]
    public Task GuardarAsync() =>
        AplicarAsync(api.GuardarDepositoAsync(Elegido?.Id, new GuardarDepositoDto(Nombre, Direccion, Principal)), "Depósito guardado.");

    [RelayCommand]
    public async Task CambiarActivoAsync()
    {
        if (Elegido is { } d)
        {
            await AplicarAsync(api.CambiarActivoDepositoAsync(d.Id, !d.Activo), d.Activo ? "Depósito dado de baja." : "Depósito reactivado.");
        }
    }

    private async Task AplicarAsync(Task<ResultadoApi<DepositoFichaDto>> pedido, string aviso)
    {
        var r = await pedido;
        if (!r.Correcto)
        {
            Mensaje = null;
            Error = r.Error;
            return;
        }

        await CargarAsync(r.Valor!.Id); // al cambiar el principal también cambia otra fila
        Mensaje = aviso;
    }

    private async Task CargarAsync(Guid? elegir)
    {
        var r = await api.FichasDepositosAsync();
        Depositos.Clear();
        foreach (var d in r.Valor ?? [])
        {
            Depositos.Add(d);
        }

        Elegido = Depositos.FirstOrDefault(d => d.Id == elegir);
        Error = r.Error;
    }
}
