using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Tesoreria;
using ErpRepuestos.Domain.Ventas;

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
    private string codigo = "";

    [ObservableProperty]
    private string razonSocial = "";

    [ObservableProperty]
    private string cuit = "";

    [ObservableProperty]
    private string numero = "";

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
    [NotifyPropertyChangedFor(nameof(Abierto), nameof(PuedeAnular), nameof(TextoTitulo), nameof(TextoEstado), nameof(TotalesDetalle), nameof(TextoRegistrado),
        nameof(TotalComprobantes))]
    private ReciboDto? detalle;

    public bool Abierto => Detalle is not null;

    public bool PuedeAnular => puedeAnular && Detalle is { Anulado: false };

    public string TextoTitulo => Detalle is not { } d ? "" : $"Consulta de {Textos.Recibo.ToLowerInvariant()} · {d.NumeroCompleto} · {d.Fecha:dd/MM/yyyy}";

    public string TextoRegistrado => Detalle?.RegistradoEn.ToLocalTime().ToString("dd/MM/yyyy HH:mm") ?? "";

    /// <summary>Lo cancelado de todos los comprobantes.</summary>
    public decimal TotalComprobantes => Detalle?.Aplicaciones.Sum(a => a.Importe) ?? 0;

    /// <summary>Un renglón por medio de pago, con cero en los que no se usaron, como para controlar de un vistazo.</summary>
    public IReadOnlyList<TotalDeMedio> TotalesDetalle
    {
        get
        {
            if (Detalle is not { } d)
            {
                return [];
            }

            decimal De(params MedioPago[] medios) => d.Pagos.Where(p => medios.Any(m => p.Medio == m.ToString())).Sum(p => p.Importe);
            var totales = new List<TotalDeMedio>
            {
                new("Efectivo", Importe(De(MedioPago.Efectivo))), new("Dólares", Importe(De(MedioPago.Dolares))),
                new("Cheques", Importe(De(MedioPago.Cheque, MedioPago.ChequePropio))), new("Transferencias", Importe(De(MedioPago.Transferencia))),
                new("Retenciones", Importe(De(MedioPago.Retencion))), new("Descuento", Importe(d.Descuento)), new("Queda a cuenta", Importe(d.ACuenta)),
            };
            if (!Textos.DeProveedores)
            {
                totales.Insert(3, new("Tarjetas", Importe(De(MedioPago.Tarjeta))));
            }
            else if (d.Ponderado is { } dias)
            {
                totales.Add(new("Días ponderados", dias.ToString("N2")));
            }

            return totales;

            static string Importe(decimal x) => x.ToString("N2");
        }
    }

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
        long? buscado = null;
        if (!string.IsNullOrWhiteSpace(Numero))
        {
            // Vale "123" o el número completo "0001-00000123".
            if (!long.TryParse(Numero.Trim().Split('-')[^1], out var leido))
            {
                Error = "El número tiene que ser solo el del comprobante (ej. 123).";
                return;
            }

            buscado = leido;
        }

        var r = await cuentas.RecibosAsync(new FiltroRecibosDto(Desde is { } d ? DateOnly.FromDateTime(d) : null,
            Hasta is { } h ? DateOnly.FromDateTime(h) : null, Codigo, MuestraAnulados, RazonSocial, Cuit, buscado));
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
        ["Fecha", "Número", "Código", "Razón social", Textos.Persona, "Usuario", "Efectivo", "Dólares", "Tarjeta", "Transferencia", "Cheque", "Cheque propio", "Retención", "Total", "Descuento", "Días ponderados", "Anulado"],
        Filas.Select(f => new object?[] { f.Fecha, f.NumeroCompleto, f.Codigo, f.RazonSocial, f.Cobrador, f.Usuario, f.Efectivo, f.Dolares, f.Tarjeta, f.Transferencia, f.Cheque,
            f.ChequePropio, f.Retencion, f.Total, f.Descuento, f.Ponderado, f.Anulado ? "Sí" : "" }).ToList());

    TablaExportable? IExportable.Exportar() => Exportar();
}

/// <summary>Un renglón de los totales de la consulta: "Cheques", "1.500.000,00".</summary>
public sealed record TotalDeMedio(string Nombre, string Valor);
