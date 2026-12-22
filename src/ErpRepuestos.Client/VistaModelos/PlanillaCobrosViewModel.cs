using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Tesoreria;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Planilla de cobros: los recibos con lo que entró por cada medio, su detalle y la anulación.</summary>
public sealed partial class PlanillaCobrosViewModel(ICuentas cuentas, bool puedeAnular) : PestanaViewModel(cuentas.Textos.Planilla, ""), IExportable, IDependeDelModo
{
    public TextosCuentas Textos => cuentas.Textos;

    [ObservableProperty]
    private DateTime? desde = DateTime.Today.AddDays(-7);

    [ObservableProperty]
    private DateTime? hasta = DateTime.Today;

    [ObservableProperty]
    private string texto = "";

    [ObservableProperty]
    private bool muestraAnulados;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Totales))]
    private IReadOnlyList<ReciboResumenDto> filas = [];

    [ObservableProperty]
    private ReciboResumenDto? seleccionada;

    [ObservableProperty]
    private string? error;

    [ObservableProperty]
    private string? mensaje;

    /// <summary>La suma de los vigentes, en un renglón.</summary>
    public ReciboResumenDto Totales
    {
        get
        {
            var v = Filas.Where(f => !f.Anulado).ToList();
            return new(Guid.Empty, $"{v.Count} {Textos.Recibo.ToLowerInvariant()}{(v.Count == 1 ? "" : "s")}", default, "", "", null, v.Sum(f => f.Efectivo), v.Sum(f => f.Dolares),
                v.Sum(f => f.Tarjeta), v.Sum(f => f.Transferencia), v.Sum(f => f.Cheque), v.Sum(f => f.Retencion), v.Sum(f => f.Total), v.Sum(f => f.Descuento), false,
                v.Sum(f => f.ChequePropio));
        }
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Abierto), nameof(PuedeAnular), nameof(TextoTitulo), nameof(TextoEstado))]
    private ReciboDto? detalle;

    public bool Abierto => Detalle is not null;

    public bool PuedeAnular => puedeAnular && Detalle is { Anulado: false };

    public string TextoTitulo => Detalle is not { } d ? "" : $"{Textos.Recibo} {d.NumeroCompleto} · {d.Fecha:dd/MM/yyyy}";

    public string? TextoEstado => Detalle is not { Anulado: true } d ? null
        : $"Anulado por {d.AnuladoPor} el {d.AnuladoEn?.ToLocalTime():dd/MM/yyyy HH:mm}: {d.MotivoAnulacion}";

    [ObservableProperty]
    private bool mostrarAnular;

    [ObservableProperty]
    private string motivoAnulacion = "";

    partial void OnMuestraAnuladosChanged(bool value) => BuscarCommand.Execute(null);

    [RelayCommand]
    public async Task BuscarAsync()
    {
        var r = await cuentas.RecibosAsync(new FiltroRecibosDto(Desde is { } d ? DateOnly.FromDateTime(d) : null,
            Hasta is { } h ? DateOnly.FromDateTime(h) : null, Texto, MuestraAnulados));
        Error = r.Error;
        Filas = r.Valor ?? [];
        Seleccionada = Filas.FirstOrDefault();
    }

    public async Task AbrirAsync()
    {
        if (Seleccionada is null)
        {
            return;
        }

        Mensaje = null;
        var r = await cuentas.ReciboAsync(Seleccionada.Id);
        Error = r.Error;
        MostrarAnular = false;
        Detalle = r.Valor;
    }

    [RelayCommand]
    public void Imprimir()
    {
        if (Detalle is { } d)
        {
            PedirImpresion(Textos.DeProveedores ? ClaseImpreso.Pago : ClaseImpreso.Recibo, d.Id);
        }
    }

    [RelayCommand]
    public async Task VolverAsync()
    {
        Detalle = null;
        MostrarAnular = false;
        await BuscarAsync();
    }

    [RelayCommand]
    public void PedirAnular()
    {
        MotivoAnulacion = "";
        MostrarAnular = true;
    }

    [RelayCommand]
    public void NoAnular() => MostrarAnular = false;

    [RelayCommand]
    public async Task AnularAsync()
    {
        if (string.IsNullOrWhiteSpace(MotivoAnulacion))
        {
            Error = "Cargá el motivo de la anulación.";
            return;
        }

        var r = await cuentas.AnularReciboAsync(Detalle!.Id, MotivoAnulacion);
        Error = r.Error;
        if (r.Correcto)
        {
            MostrarAnular = false;
            Detalle = r.Valor;
            Mensaje = $"{r.Valor!.NumeroCompleto} anulado: la deuda volvió a la cuenta.";
        }
    }

    public TablaExportable Exportar() => new(Titulo,
        ["Fecha", "Número", "Código", "Razón social", Textos.Persona, "Efectivo", "Dólares", "Tarjeta", "Transferencia", "Cheque", "Cheque propio", "Retención", "Total", "Descuento", "Anulado"],
        Filas.Select(f => new object?[] { f.Fecha, f.NumeroCompleto, f.Codigo, f.RazonSocial, f.Cobrador, f.Efectivo, f.Dolares, f.Tarjeta, f.Transferencia, f.Cheque,
            f.ChequePropio, f.Retencion, f.Total, f.Descuento, f.Anulado ? "Sí" : "" }).ToList());

    TablaExportable? IExportable.Exportar() => Exportar();
}
