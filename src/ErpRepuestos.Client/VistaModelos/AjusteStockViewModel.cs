using System.Collections.ObjectModel;
using Avalonia.Data.Converters;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Contratos.Inventario;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>
/// Ajuste manual de stock, en el orden del sistema anterior: primero el artículo (código + Enter o descripción),
/// después el depósito y la cantidad. Dos solapas: "Ingreso / Egreso" suma o resta unidades,
/// y "Ajuste por conteo" deja el stock en lo que se contó (por ejemplo, después de un inventario).
/// A la derecha se ve el stock actual y cómo queda antes de grabar.
/// </summary>
public partial class AjusteStockViewModel(IApiStock api, IApiArticulos apiArticulos)
    : PestanaViewModel(Titulos.AjustesStock, "Ingresos, egresos y ajustes por inventario.")
{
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

    [ObservableProperty] private string codigo = "";

    /// <summary>El artículo elegido (por código o por descripción).</summary>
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

    /// <summary>Pide a la vista que lleve el cursor a un campo: "Cantidad" al elegir el artículo, "Codigo" después de grabar.</summary>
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

    /// <summary>Para el desplegable de la descripción: los artículos activos que tienen todas las palabras escritas.</summary>
    public async Task<IEnumerable<object>> BuscarPorDescripcionAsync(string? texto, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(texto) || texto.Trim().Length < 2)
        {
            return [];
        }

        var resultado = await apiArticulos.BuscarArticulosAsync(new FiltroArticulosDto(Descripcion: texto, Tamano: 30));
        return resultado.Valor?.Items ?? [];
    }

    /// <summary>Enter en el código: trae ese artículo.</summary>
    [RelayCommand]
    private async Task BuscarCodigoAsync()
    {
        Mensaje = null;
        var codigo = Codigo.Trim();
        if (codigo.Length == 0 || !codigo.All(char.IsAsciiDigit))
        {
            Error = "Escribí el código del artículo (solo números).";
            return;
        }

        var resultado = await apiArticulos.ObtenerArticuloPorCodigoAsync(codigo);
        if (!resultado.Correcto)
        {
            Error = resultado.Error;
            return;
        }

        if (resultado.Valor is not { Activo: true } a)
        {
            Error = $"No hay ningún artículo activo con el código {codigo}.";
            return;
        }

        var encontrado = new ArticuloResumenDto(a.Id, a.Codigo, a.Descripcion, null, null, a.MonedaCosto, a.Costo, a.Precios,
            a.Activo, a.PublicarWeb, a.PermiteStockNegativo);
        Articulo = encontrado;
        await Carga;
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

        Codigo = value.Codigo;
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
            FocoPedido?.Invoke("Codigo");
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
