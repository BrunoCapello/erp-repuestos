using System.Collections.ObjectModel;
using Avalonia.Data.Converters;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Contratos.Inventario;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>
/// Ajuste manual de stock, en el orden del sistema anterior: primero el artículo (código, código de origen o descripción, y Enter),
/// después el depósito y la cantidad. Dos solapas: "Ingreso / Egreso" suma o resta unidades,
/// y "Ajuste por conteo" deja el stock en lo que se contó (por ejemplo, después de un inventario).
/// A la derecha se ve el stock actual y cómo queda antes de grabar.
/// </summary>
public partial class AjusteStockViewModel : PestanaViewModel
{
    private readonly IApiStock api;

    public AjusteStockViewModel(IApiStock api, IApiArticulos apiArticulos)
        : base(Titulos.AjustesStock, "Ingresos, egresos y ajustes por inventario.")
    {
        this.api = api;
        Buscador = new BuscadorArticuloViewModel(apiArticulos);
        Buscador.Elegido += a =>
        {
            Mensaje = null;
            Articulo = a;
            return Carga;
        };
        Buscador.Seguir += () => FocoPedido?.Invoke("Cantidad");
    }

    /// <summary>La barra para elegir el artículo.</summary>
    public BuscadorArticuloViewModel Buscador { get; }

    public const int SolapaIngresoEgreso = 0;
    public const int SolapaConteo = 1;

    public static IReadOnlyList<OpcionTexto> Motivos { get; } = [new("AjusteManual", "Ajuste manual"), new("Inventario", "Inventario")];

    /// <summary>"AjusteManual" → "Ajuste manual", para el historial de movimientos.</summary>
    public static FuncValueConverter<string?, string?> TextoMotivo { get; } =
        new(m => m switch
        {
            "SaldoInicial" => "Saldo inicial",
            "Venta" => "Venta",
            "DevolucionVenta" => "Devolución de venta",
            "DevolucionCompra" => "Devolución a proveedor",
            "AnulacionCompra" => "Compra anulada",
            _ => null,
        } ?? Motivos.FirstOrDefault(o => o.Valor == m)?.Texto ?? m);

    public ObservableCollection<DepositoDto> Depositos { get; } = [];
    public ObservableCollection<StockEnDepositoDto> StockPorDeposito { get; } = [];
    public ObservableCollection<MovimientoStockDto> Movimientos { get; } = [];

    /// <summary>El artículo elegido.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HayArticulo))]
    [NotifyCanExecuteChangedFor(nameof(GrabarCommand))]
    private ArticuloResumenDto? articulo;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StockDeposito), nameof(StockTotal), nameof(NuevoStockDeposito), nameof(NuevoStockTotal), nameof(QuedaNegativo))]
    private StockArticuloDetalleDto? detalle;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StockDeposito), nameof(NuevoStockDeposito), nameof(NuevoStockTotal), nameof(QuedaNegativo))]
    [NotifyCanExecuteChangedFor(nameof(GrabarCommand))]
    private DepositoDto? deposito;

    [ObservableProperty] private DateTime? fecha = DateTime.Today;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NuevoStockDeposito), nameof(NuevoStockTotal), nameof(QuedaNegativo))]
    [NotifyCanExecuteChangedFor(nameof(GrabarCommand))]
    private int solapa;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NuevoStockDeposito), nameof(NuevoStockTotal), nameof(QuedaNegativo))]
    [NotifyCanExecuteChangedFor(nameof(GrabarCommand))]
    private decimal? cantidadIngreso;

    [ObservableProperty] private OpcionTexto motivoIngreso = Motivos[0];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NuevoStockDeposito), nameof(NuevoStockTotal), nameof(QuedaNegativo))]
    [NotifyCanExecuteChangedFor(nameof(GrabarCommand))]
    private decimal? cantidadEgreso;

    [ObservableProperty] private OpcionTexto motivoEgreso = Motivos[0];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NuevoStockDeposito), nameof(NuevoStockTotal), nameof(QuedaNegativo))]
    [NotifyCanExecuteChangedFor(nameof(GrabarCommand))]
    private decimal? cantidadContada;

    [ObservableProperty] private OpcionTexto motivoConteo = Motivos[1];

    [ObservableProperty] private string? observaciones;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GrabarCommand))]
    private bool ocupado;

    [ObservableProperty] private string? mensaje;
    [ObservableProperty] private string? error;

    public bool HayArticulo => Articulo is not null;

    /// <summary>Pide a la vista que lleve el cursor a la cantidad.</summary>
    public event Action<string>? FocoPedido;

    public decimal? StockDeposito => Detalle is null || Deposito is null
        ? null
        : Detalle.Depositos.FirstOrDefault(d => d.DepositoId == Deposito.Id)?.Cantidad ?? 0;

    public decimal? StockTotal => Detalle?.Total;

    /// <summary>Cuánto cambia el stock con lo cargado: positivo entra, negativo sale.</summary>
    public decimal Diferencia => Solapa == SolapaConteo
        ? CantidadContada is { } contada && StockDeposito is { } actual ? contada - actual : 0
        : (CantidadIngreso ?? 0) - (CantidadEgreso ?? 0);

    public decimal? NuevoStockDeposito => StockDeposito + Diferencia;

    public decimal? NuevoStockTotal => StockTotal + Diferencia;

    /// <summary>El stock del depósito quedaría negativo y el artículo no lo permite.</summary>
    public bool QuedaNegativo => NuevoStockDeposito < 0 && Detalle?.PermiteStockNegativo == false;

    public async Task IniciarAsync()
    {
        var depositos = await api.ListarDepositosAsync();
        Error = depositos.Error;
        Depositos.Clear();
        foreach (var d in depositos.Valor ?? [])
        {
            Depositos.Add(d);
        }

        Deposito = Depositos.FirstOrDefault();
    }

    /// <summary>La carga del stock del artículo elegido (las pruebas la esperan).</summary>
    public Task Carga { get; private set; } = Task.CompletedTask;

    partial void OnArticuloChanged(ArticuloResumenDto? value) => Carga = CargarArticuloAsync(value);

    private async Task CargarArticuloAsync(ArticuloResumenDto? value)
    {
        Error = null;
        Detalle = null;
        StockPorDeposito.Clear();
        Movimientos.Clear();
        if (value is null)
        {
            return;
        }

        await RecargarAsync(value.Id);
        FocoPedido?.Invoke("Cantidad");
    }

    [RelayCommand(CanExecute = nameof(PuedeGrabar))]
    private async Task GrabarAsync()
    {
        if (Articulo is not { } elegido || Deposito is not { } dep)
        {
            return;
        }

        if (!Buscador.AlDia)
        {
            Error = $"El ajuste es para {elegido.Codigo} · {elegido.Descripcion}, pero escribiste otra cosa. Dale Enter para buscarla.";
            Buscador.Enfocar();
            return;
        }

        var ajuste = Armar(elegido.Id, dep.Id);
        if (ajuste is null)
        {
            return;
        }

        Ocupado = true;
        Mensaje = null;
        Error = null;
        try
        {
            var anterior = StockDeposito;
            var resultado = await api.AjustarStockAsync(ajuste);
            if (!resultado.Correcto)
            {
                Error = resultado.Error;
                return;
            }

            CantidadIngreso = null;
            CantidadEgreso = null;
            CantidadContada = null;
            Observaciones = null;
            await RecargarAsync(elegido.Id);
            Buscador.Enfocar();
            Mensaje = $"Ajuste grabado. {elegido.Codigo} · {elegido.Descripcion}: en {dep.Nombre} pasó de {anterior:#,0.###} a {StockDeposito:#,0.###}.";
        }
        finally
        {
            Ocupado = false;
        }
    }

    private bool PuedeGrabar() => !Ocupado && Articulo is not null && Deposito is not null && Diferencia != 0;

    /// <summary>Arma el pedido según la solapa. En "Ingreso / Egreso" se carga uno de los dos.</summary>
    private NuevoAjusteStockDto? Armar(Guid articuloId, Guid depositoId)
    {
        var dia = Fecha is { } f ? DateOnly.FromDateTime(f) : (DateOnly?)null;
        var obs = string.IsNullOrWhiteSpace(Observaciones) ? null : Observaciones.Trim();
        if (Solapa == SolapaConteo)
        {
            return new NuevoAjusteStockDto(articuloId, depositoId, "Conteo", CantidadContada ?? 0, MotivoConteo.Valor, obs, dia);
        }

        var ingreso = CantidadIngreso ?? 0;
        var egreso = CantidadEgreso ?? 0;
        if (ingreso > 0 && egreso > 0)
        {
            Error = "Cargá un ingreso o un egreso, no los dos a la vez.";
            return null;
        }

        if (ingreso < 0 || egreso < 0)
        {
            Error = "Las cantidades van en positivo: para restar usá Egreso.";
            return null;
        }

        return ingreso > 0
            ? new NuevoAjusteStockDto(articuloId, depositoId, "Ingreso", ingreso, MotivoIngreso.Valor, obs, dia)
            : new NuevoAjusteStockDto(articuloId, depositoId, "Egreso", egreso, MotivoEgreso.Valor, obs, dia);
    }

    private async Task RecargarAsync(Guid articuloId)
    {
        var detalle = await api.StockDeArticuloAsync(articuloId);
        if (Articulo?.Id != articuloId)
        {
            return;
        }

        Error ??= detalle.Error;
        Detalle = detalle.Valor;
        StockPorDeposito.Clear();
        foreach (var d in detalle.Valor?.Depositos ?? [])
        {
            StockPorDeposito.Add(d);
        }

        var movimientos = await api.MovimientosStockAsync(articuloId);
        if (Articulo?.Id != articuloId)
        {
            return;
        }

        Movimientos.Clear();
        foreach (var m in (movimientos.Valor ?? []).Take(10))
        {
            Movimientos.Add(m);
        }
    }
}
