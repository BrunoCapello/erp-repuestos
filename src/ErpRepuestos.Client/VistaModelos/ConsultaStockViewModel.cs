using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Inventario;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Una fila de la consulta. Las que tienen costo cero se marcan en rojo: su valorizado no suma.</summary>
public sealed record FilaStock(StockArticuloDto Dato)
{
    public bool SinCosto => Dato.CostoUnitario == 0;

    public bool Negativo => Dato.Stock < 0;
}

/// <summary>
/// Consulta de stock (inventario valorizado): filtros con "Todos" al lado, como en Artículos,
/// qué stock mostrar (menor, igual o mayor a cero) y el total valorizado al costo en pesos.
/// </summary>
/// <param name="veCostos">Sin esto se ve el stock sin valorizar.</param>
public partial class ConsultaStockViewModel(IApiStock api, IApiArticulos apiArticulos, bool veCostos)
    : PestanaViewModel(Titulos.ConsultaStock, veCostos ? "Stock por artículo y depósito, valorizado al costo." : "Stock por artículo y depósito."), IExportable
{
    public static IReadOnlyList<OpcionTexto> Costos { get; } = [new("", "Reposición"), new("UltimaCompra", "Última compra")];

    public bool VeCostos => veCostos;

    private int ultimaConsulta;

    /// <summary>La barra: código, código de origen o descripción.</summary>
    public FiltroCampo FiltroTexto { get; } = new();
    public FiltroRango<string> FiltroCodigo { get; } = new();
    public FiltroLista FiltroMarca { get; } = new("marca");
    public FiltroLista FiltroFamilia { get; } = new("familia");
    public FiltroLista FiltroRubro { get; } = new("rubro");
    public FiltroLista FiltroDeposito { get; } = new("depósito");

    public ObservableCollection<FilaStock> Filas { get; } = [];

    /// <summary>El stock como estaba al final de ese día. Vacío o hoy: el de ahora.</summary>
    [ObservableProperty] private DateTime? fecha = DateTime.Today;

    [ObservableProperty] private OpcionTexto costo = Costos[0];

    [ObservableProperty] private bool menorACero;
    [ObservableProperty] private bool igualACero;
    [ObservableProperty] private bool mayorACero = true;

    /// <summary>Lo que hay que reponer. Mientras está tildado, "Con stock" no se usa.</summary>
    [ObservableProperty] private bool bajoMinimo;

    /// <summary>Lo que se está viendo es el listado de bajo mínimo (se muestran las columnas Mínimo y Faltan).</summary>
    [ObservableProperty] private bool conMinimo;

    /// <summary>Se tocó Imprimir: las filas, si es el de bajo mínimo y los filtros en palabras.</summary>
    public event Action<IReadOnlyList<StockArticuloDto>, bool, string>? ListadoPedido;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoTotal), nameof(TextoResumen))]
    private ConsultaStockDto? resultado;

    [ObservableProperty] private bool ocupado;

    [ObservableProperty] private string? error;

    [ObservableProperty] private FilaStock? seleccionada;

    public string TextoTotal => Resultado?.Total is not { } total ? "" : total.ToString("C2", CultureInfo.CurrentCulture);

    public string TextoResumen => Resultado switch
    {
        null => "",
        { Items.Count: 0 } when ConMinimo => "Ningún artículo está por debajo de su stock mínimo.",
        { Items.Count: 0 } when FiltroTexto.Valor is not null && (MenorACero || IgualACero || MayorACero) && !(MenorACero && IgualACero && MayorACero)
            => "0 artículos. Puede que exista con otro stock: probá con las otras tildes de \"Con stock\".",
        { Items.Count: 1 } r => Resumen("1 artículo", r),
        var r => Resumen($"{r.Items.Count} artículos", r),
    };

    public string TextoCotizacion => cotizacion is { } c ? $"Dólar: {c.ToString("C2", CultureInfo.CurrentCulture)}" : "";

    private decimal? cotizacion;

    public async Task IniciarAsync()
    {
        var depositos = await api.ListarDepositosAsync();
        Error = depositos.Error;
        FiltroDeposito.Cargar((depositos.Valor ?? []).Select(d => new Opcion(d.Id, d.Nombre)));
        await Llenar("marcas", FiltroMarca);
        await Llenar("familias", FiltroFamilia);
        await Llenar("rubros", FiltroRubro);
        await ActualizarAsync();

        async Task Llenar(string tipo, FiltroLista filtro)
        {
            var lista = await apiArticulos.ListarClasificacionAsync(tipo, inactivos: false);
            Error ??= lista.Error;
            filtro.Cargar((lista.Valor ?? []).Select(c => new Opcion(c.Id, c.Nombre)));
        }
    }

    partial void OnFechaChanged(DateTime? value) => _ = ActualizarAsync();
    partial void OnCostoChanged(OpcionTexto value) => _ = ActualizarAsync();
    partial void OnMenorACeroChanged(bool value) => _ = ActualizarAsync();
    partial void OnIgualACeroChanged(bool value) => _ = ActualizarAsync();
    partial void OnMayorACeroChanged(bool value) => _ = ActualizarAsync();
    partial void OnBajoMinimoChanged(bool value) => _ = ActualizarAsync();

    [RelayCommand]
    private async Task LimpiarFiltrosAsync()
    {
        FiltroTexto.Todos = true;
        FiltroCodigo.Todos = true;
        FiltroMarca.Todos = true;
        FiltroFamilia.Todos = true;
        FiltroRubro.Todos = true;
        FiltroDeposito.Todos = true;
        BajoMinimo = false;
        await ActualizarAsync();
    }

    [RelayCommand]
    private void Imprimir()
    {
        if (Resultado is not { Items.Count: > 0 } r)
        {
            Error = "No hay artículos para imprimir con esos filtros.";
            return;
        }

        ListadoPedido?.Invoke(r.Items, ConMinimo, filtroAplicado);
    }

    private string filtroAplicado = "";

    private string DescripcionFiltro()
    {
        var partes = new List<(string Nombre, string? Valor)>
        {
            ("búsqueda", FiltroTexto.Valor),
            ("código desde", FiltroCodigo.Todos ? null : FiltroCodigo.Desde), ("código hasta", FiltroCodigo.Todos ? null : FiltroCodigo.Hasta),
            ("marca", FiltroMarca.Valor), ("familia", FiltroFamilia.Valor), ("rubro", FiltroRubro.Valor), ("depósito", FiltroDeposito.Valor),
            ("stock al", Fecha is { } dia && dia.Date < DateTime.Today ? dia.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture) : null),
        }.Where(p => !string.IsNullOrWhiteSpace(p.Valor)).Select(p => $"{p.Nombre} {p.Valor}").ToList();
        if (!BajoMinimo && (MenorACero || IgualACero || MayorACero) && !(MenorACero && IgualACero && MayorACero))
        {
            var tildes = new[] { (MenorACero, "menor a cero"), (IgualACero, "igual a cero"), (MayorACero, "mayor a cero") }.Where(t => t.Item1).Select(t => t.Item2);
            partes.Add("stock " + string.Join(" o ", tildes));
        }

        return partes.Count == 0 ? "todos" : string.Join(", ", partes);
    }

    [RelayCommand]
    private async Task ActualizarAsync()
    {
        var esta = Interlocked.Increment(ref ultimaConsulta);
        Error = null;
        if (!Codigo(FiltroCodigo.Todos ? null : FiltroCodigo.Desde, out var desde)
            || !Codigo(FiltroCodigo.Todos ? null : FiltroCodigo.Hasta, out var hasta))
        {
            Error = "Los códigos desde y hasta tienen que ser números.";
            return;
        }

        if (new[] { FiltroMarca, FiltroFamilia, FiltroRubro, FiltroDeposito }.FirstOrDefault(f => f.Invalido) is { } invalido)
        {
            Error = $"No existe \"{invalido.Valor}\" como {invalido.Nombre}.";
            return;
        }

        Ocupado = true;
        var (soloBajoMinimo, descripcion) = (BajoMinimo, DescripcionFiltro());
        try
        {
            var respuesta = await api.ConsultarStockAsync(new FiltroStockDto(
                desde, hasta, FiltroMarca.Id, FiltroFamilia.Id, FiltroRubro.Id, FiltroDeposito.Id,
                MenorACero ? true : null, IgualACero ? true : null, MayorACero ? true : null,
                Fecha is { } dia && dia.Date < DateTime.Today ? DateOnly.FromDateTime(dia) : null, Costo.Valor.Length == 0 ? null : Costo.Valor, FiltroTexto.Valor,
                soloBajoMinimo ? true : null));
            if (esta != Volatile.Read(ref ultimaConsulta))
            {
                return;
            }

            if (!respuesta.Correcto)
            {
                Error = respuesta.Error;
                return;
            }

            (ConMinimo, filtroAplicado) = (soloBajoMinimo, descripcion);
            Filas.Clear();
            foreach (var item in respuesta.Valor!.Items)
            {
                Filas.Add(new FilaStock(item));
            }

            cotizacion = respuesta.Valor.CotizacionDolar;
            OnPropertyChanged(nameof(TextoCotizacion));
            Resultado = respuesta.Valor;
            Seleccionada = Filas.FirstOrDefault();
        }
        finally
        {
            if (esta == Volatile.Read(ref ultimaConsulta))
            {
                Ocupado = false;
            }
        }
    }

    TablaExportable? IExportable.Exportar() => Resultado is null ? null : new TablaExportable(ConMinimo ? "Stock bajo mínimo" : "Stock",
        ["Código", "Cód. origen", "Descripción", "Proveedor", "Rubro", "Stock", "Mínimo", "Faltan", "En tránsito", .. veCostos ? new[] { "Costo unitario", "Valorizado" } : []],
        Resultado.Items.Select(i => (object?[])[i.Codigo, i.CodigoProveedor, i.Descripcion, i.Proveedor, i.Rubro, i.Stock, i.Minimo, i.Faltan, i.EnTransito,
            .. veCostos ? new object?[] { i.CostoUnitario, i.Valorizado } : []]).ToList());

    private static string Resumen(string articulos, ConsultaStockDto r) =>
        r.SinCosto == 0 ? articulos : $"{articulos} · {r.SinCosto} sin costo (no suman al total)";

    private static bool Codigo(string? texto, out int? codigo)
    {
        codigo = null;
        if (string.IsNullOrWhiteSpace(texto))
        {
            return true;
        }

        if (int.TryParse(texto.Trim(), out var n))
        {
            codigo = n;
            return true;
        }

        return false;
    }
}
