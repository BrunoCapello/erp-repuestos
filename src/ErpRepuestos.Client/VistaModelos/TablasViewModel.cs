using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Domain.Configuracion;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Las opciones de un combo de los comprobantes (clases, cuentas, transportes) con su alta, cambio y baja.</summary>
public sealed partial class TablaAuxiliar(IApiVentas api, TipoTabla tipo, string titulo, string ayuda) : ObservableObject
{
    public string Titulo { get; } = titulo;

    public string Ayuda { get; } = ayuda;

    /// <summary>Los campos dinámicos no se eligen: no tienen opción por defecto.</summary>
    public bool TienePorDefecto { get; } = tipo is not (TipoTabla.CampoDinamico or TipoTabla.Banco or TipoTabla.Zona);

    public ObservableCollection<ItemTablaDto> Items { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GuardarCommand), nameof(CambiarActivoCommand))]
    private ItemTablaDto? seleccionado;

    [ObservableProperty]
    private string codigo = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AgregarCommand), nameof(GuardarCommand))]
    private string nombre = "";

    /// <summary>La que viene elegida en un comprobante nuevo.</summary>
    [ObservableProperty]
    private bool porDefecto;

    [ObservableProperty]
    private string? error;

    partial void OnSeleccionadoChanged(ItemTablaDto? value)
    {
        Codigo = value?.Codigo ?? "";
        Nombre = value?.Nombre ?? "";
        PorDefecto = value?.PorDefecto ?? false;
    }

    public async Task CargarAsync()
    {
        var resultado = await api.ListarTablaAsync(tipo.ToString(), inactivos: true);
        Error = resultado.Error;
        Items.Clear();
        foreach (var i in resultado.Valor ?? [])
        {
            Items.Add(i);
        }
    }

    private GuardarItemTablaDto Datos => new(string.IsNullOrWhiteSpace(Codigo) ? null : Codigo.Trim(), Nombre.Trim(), PorDefecto);

    [RelayCommand(CanExecute = nameof(HayNombre))]
    private async Task AgregarAsync()
    {
        if (await AplicarAsync(api.GuardarItemTablaAsync(tipo.ToString(), null, Datos)))
        {
            Seleccionado = null;
            Codigo = Nombre = "";
            PorDefecto = false;
        }
    }

    [RelayCommand(CanExecute = nameof(PuedeGuardar))]
    private Task GuardarAsync() => AplicarAsync(api.GuardarItemTablaAsync(tipo.ToString(), Seleccionado!.Id, Datos));

    /// <summary>Da de baja el elegido, o lo reactiva si estaba de baja.</summary>
    [RelayCommand(CanExecute = nameof(HaySeleccionado))]
    private Task CambiarActivoAsync() => AplicarAsync(api.CambiarActivoItemTablaAsync(tipo.ToString(), Seleccionado!.Id, !Seleccionado.Activo));

    private bool HayNombre() => Nombre.Trim().Length > 0;

    private bool PuedeGuardar() => Seleccionado is not null && HayNombre();

    private bool HaySeleccionado() => Seleccionado is not null;

    private async Task<bool> AplicarAsync(Task<ResultadoApi<ItemTablaDto>> pedido)
    {
        var resultado = await pedido;
        if (!resultado.Correcto)
        {
            Error = resultado.Error;
            return false;
        }

        await CargarAsync(); // la opción por defecto puede haber cambiado en otra fila
        Seleccionado = Items.FirstOrDefault(i => i.Id == resultado.Valor!.Id);
        return true;
    }
}

/// <summary>Configuración → Empresa → Tablas auxiliares: las opciones de los combos de la factura.</summary>
public sealed class TablasViewModel : PestanaViewModel
{
    public TablasViewModel(IApiVentas api)
        : base(Titulos.Tablas, "")
    {
        Tablas =
        [
            new(api, TipoTabla.ClaseComprobante, "Clases de comprobante", "Ej. Bienes de cambio, Servicios."),
            new(api, TipoTabla.CuentaContable, "Cuentas contables", "Ej. Ventas, Fletes. Se eligen en la factura y en Otras cuentas."),
            new(api, TipoTabla.Transporte, "Transportes", "Quién lleva la mercadería."),
            new(api, TipoTabla.Zona, "Zonas", "Zonas de reparto o de venta de los clientes."),
            new(api, TipoTabla.Banco, "Bancos", "Los que se ofrecen al cargar un cheque o una cuenta."),
            new(api, TipoTabla.CampoDinamico, "Campos dinámicos", "Datos propios que se cargan en cada comprobante, ej. Patente."),
        ];
    }

    public IReadOnlyList<TablaAuxiliar> Tablas { get; }

    public Task IniciarAsync() => Task.WhenAll(Tablas.Select(t => t.CargarAsync()));
}
