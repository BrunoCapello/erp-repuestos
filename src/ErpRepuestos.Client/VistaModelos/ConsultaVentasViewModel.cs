using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Ventas;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>
/// Consulta de ventas (Ctrl+F10): lo vendido entre dos fechas, por cliente, vendedor o circuito, con resúmenes por
/// artículo, cliente, vendedor y medio de pago. En modo gris se ven facturas y presupuestos juntos o por separado.
/// </summary>
public sealed partial class ConsultaVentasViewModel : PestanaViewModel, IExportable, IDependeDelModo
{
    private readonly IApiVentas api;

    public ConsultaVentasViewModel(IApiVentas api, ModoTrabajo modo)
        : base(Titulos.ConsultaVentas, "")
    {
        this.api = api;
        PuedeElegirCircuito = modo == ModoTrabajo.Gris;
        Circuitos = modo switch
        {
            ModoTrabajo.Blanco => [new("Blanco", "Facturas")],
            ModoTrabajo.Negro => [new("Negro", "Presupuestos")],
            _ => [new("", "Facturas y presupuestos"), new("Blanco", "Solo facturas"), new("Negro", "Solo presupuestos")],
        };
        circuito = Circuitos[0];
    }

    public IReadOnlyList<OpcionTexto> Circuitos { get; }

    /// <summary>En blanco se ven las facturas y en negro los presupuestos; los dos juntos, en gris.</summary>
    public bool PuedeElegirCircuito { get; }

    [ObservableProperty]
    private OpcionTexto circuito;

    [ObservableProperty]
    private DateTime? desde = DateTime.Today;

    [ObservableProperty]
    private DateTime? hasta = DateTime.Today;

    [ObservableProperty]
    private string codigoCliente = "";

    [ObservableProperty]
    private string razonSocial = "";

    public ObservableCollection<VendedorDto> Vendedores { get; } = [];

    [ObservableProperty]
    private VendedorDto? vendedorElegido;

    [ObservableProperty]
    private ConsultaVentasDto? resultado;

    [ObservableProperty]
    private string? aviso;

    [ObservableProperty]
    private string? error;

    [ObservableProperty]
    private bool ocupado;

    /// <summary>0 comprobantes, 1 por artículo, 2 por cliente, 3 por vendedor, 4 por medio de pago.</summary>
    [ObservableProperty]
    private int solapa;

    public async Task IniciarAsync()
    {
        await BuscarAsync();
        foreach (var v in (await api.VendedoresAsync()).Valor ?? [])
        {
            Vendedores.Add(v);
        }
    }

    [RelayCommand]
    public async Task BuscarAsync()
    {
        Error = null;
        if (Desde > Hasta)
        {
            Error = "La fecha desde es posterior a la fecha hasta.";
            return;
        }

        Ocupado = true;
        try
        {
            var r = await api.ConsultarVentasAsync(new FiltroConsultaVentasDto(
                Desde is { } d ? DateOnly.FromDateTime(d) : new DateOnly(2000, 1, 1),
                Hasta is { } h ? DateOnly.FromDateTime(h) : DateOnly.FromDateTime(DateTime.Today),
                Circuito.Valor, CodigoCliente, RazonSocial, VendedorElegido?.Usuario));
            if (!r.Correcto)
            {
                Error = r.Error;
                return;
            }

            Resultado = r.Valor;
            Aviso = r.Valor!.Cantidad > r.Valor.Comprobantes.Count
                ? $"Se listan los {r.Valor.Comprobantes.Count} más nuevos; los totales son de los {r.Valor.Cantidad}." : null;
        }
        finally
        {
            Ocupado = false;
        }
    }

    /// <summary>Botones Hoy, Mes y Mes pasado.</summary>
    [RelayCommand]
    public async Task PeriodoAsync(string cual)
    {
        var hoy = DateTime.Today;
        var primero = new DateTime(hoy.Year, hoy.Month, 1);
        (Desde, Hasta) = cual switch
        {
            "Mes" => (primero, hoy),
            "MesPasado" => (primero.AddMonths(-1), primero.AddDays(-1)),
            _ => (hoy, hoy),
        };
        await BuscarAsync();
    }

    [RelayCommand]
    public async Task LimpiarAsync()
    {
        CodigoCliente = RazonSocial = "";
        VendedorElegido = null;
        Circuito = Circuitos[0];
        await PeriodoAsync("Hoy");
    }

    public TablaExportable? Exportar()
    {
        if (Resultado is not { } r)
        {
            return null;
        }

        TablaExportable Grupo(string nombre, string cantidad, IReadOnlyList<GrupoVentaDto> filas) => new(nombre,
            ["Código", "Nombre", cantidad, "Neto", "Total", "Comisión"],
            filas.Select(g => new object?[] { g.Codigo, g.Nombre, g.Cantidad, g.Neto, g.Total, g.Comision }).ToList());
        return Solapa switch
        {
            1 => Grupo("Ventas por artículo", "Unidades", r.PorArticulo),
            2 => Grupo("Ventas por cliente", "Comprobantes", r.PorCliente),
            3 => Grupo("Ventas por vendedor", "Comprobantes", r.PorVendedor),
            4 => Grupo("Ventas por medio de pago", "Cobros", r.PorMedio),
            _ => new("Ventas",
                ["Fecha", "Comprobante", "Número", "Código", "Razón social", "CUIT", "Vendedor", "Condición", "Neto", "IVA 21 %", "IVA 10,5 %", "Exento", "Imp. internos", "Total"],
                r.Comprobantes.Select(c => new object?[] { c.Fecha, c.Nombre, c.NumeroCompleto, c.ClienteCodigo, c.RazonSocial, c.Cuit, c.Vendedor,
                    c.CondicionVenta == "CuentaCorriente" ? "Cuenta corriente" : c.CondicionVenta, c.Neto, c.Iva21, c.Iva105, c.Exento, c.ImpuestosInternos, c.Total }).ToList()),
        };
    }
}
