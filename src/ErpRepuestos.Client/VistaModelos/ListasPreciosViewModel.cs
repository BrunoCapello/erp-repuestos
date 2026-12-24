using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Articulos;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Una fila editable de la tabla de precios.</summary>
public partial class FilaTramo : ObservableObject
{
    public Guid? Id { get; init; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EjemploPublico), nameof(EjemploMayorista), nameof(EjemploMecanicos))]
    private decimal? costoDesde;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EjemploPublico))]
    private decimal? margenPublico;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EjemploMayorista))]
    private decimal? margenMayorista;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EjemploMecanicos))]
    private decimal? margenMecanicos;

    /// <summary>Precio sin IVA de un artículo que cuesta exactamente el inicio del tramo, para controlar el porcentaje.</summary>
    public decimal EjemploPublico => Math.Round((CostoDesde ?? 0) * (1 + (MargenPublico ?? 0) / 100m), 2);

    public decimal EjemploMayorista => Math.Round((CostoDesde ?? 0) * (1 + (MargenMayorista ?? 0) / 100m), 2);

    public decimal EjemploMecanicos => Math.Round((CostoDesde ?? 0) * (1 + (MargenMecanicos ?? 0) / 100m), 2);
}

/// <summary>Una lista de precios para darle a un cliente: sin costos, sin porcentajes y sin decir quién es el proveedor.</summary>
/// <param name="Lista">"Publico", "Mecanicos", "Mayorista" o "Todas".</param>
/// <param name="Filtro">Vacío: todos los artículos.</param>
public sealed record ListaParaImprimir(IReadOnlyList<ArticuloResumenDto> Articulos, string Lista, bool ConIva, string Filtro);

/// <summary>
/// Tabla de precios: tramos de costo con el porcentaje que se suma para la lista pública, la de mecánicos y la mayorista.
/// Se edita como una planilla y se guarda entera. Abajo, los artículos con el precio que les queda en cada lista.
/// </summary>
/// <param name="veCostos">Sin esto quedan solo los artículos con sus precios de venta.</param>
public partial class ListasPreciosViewModel(IApiArticulos api, bool puedeEditar, bool veCostos)
    : PestanaViewModel(Titulos.ListasPrecios, "Listas de precios por tramo de costo.")
{
    public bool PuedeEditarTabla { get; } = puedeEditar;

    public bool VeCostos { get; } = veCostos;

    public bool SoloLectura => !PuedeEditarTabla;

    public ObservableCollection<FilaTramo> Filas { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GuardarCommand), nameof(DescartarCommand))]
    private bool modificado;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GuardarCommand))]
    private bool ocupado;

    [ObservableProperty] private string? mensaje;
    [ObservableProperty] private string? error;

    // ---------- Artículos ----------

    public const int TamanoPagina = 50;

    private int ultimaBusqueda;

    /// <summary>La barra: código, código de origen o descripción.</summary>
    [ObservableProperty]
    private string busqueda = "";

    public FiltroLista FiltroRubro { get; } = new("rubro");
    public FiltroLista FiltroFamilia { get; } = new("familia");
    public FiltroLista FiltroMarca { get; } = new("marca");
    public FiltroProveedor FiltroProveedor { get; } = new();

    [ObservableProperty]
    private IReadOnlyList<ArticuloResumenDto> articulos = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoPagina))]
    [NotifyCanExecuteChangedFor(nameof(AnteriorCommand), nameof(SiguienteCommand))]
    private int total;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoPagina))]
    [NotifyCanExecuteChangedFor(nameof(AnteriorCommand), nameof(SiguienteCommand))]
    private int pagina = 1;

    private int TotalPaginas => Math.Max(1, (Total + TamanoPagina - 1) / TamanoPagina);

    public string TextoPagina => Total == 0 ? "Sin resultados" : $"Página {Pagina} de {TotalPaginas} · {Total} artículos";

    [RelayCommand]
    private Task BuscarAsync() => CargarArticulosAsync(1);

    [RelayCommand(CanExecute = nameof(HayAnterior))]
    private Task AnteriorAsync() => CargarArticulosAsync(Pagina - 1);

    [RelayCommand(CanExecute = nameof(HaySiguiente))]
    private Task SiguienteAsync() => CargarArticulosAsync(Pagina + 1);

    private bool HayAnterior() => Pagina > 1;

    private bool HaySiguiente() => Pagina < TotalPaginas;

    [RelayCommand]
    private Task LimpiarFiltrosAsync()
    {
        Busqueda = "";
        foreach (var filtro in Filtros)
        {
            filtro.Todos = true;
        }

        return CargarArticulosAsync(1);
    }

    private FiltroLista[] Filtros => [FiltroRubro, FiltroFamilia, FiltroMarca, FiltroProveedor];

    /// <summary>null, con el error a la vista, si lo escrito en un filtro no es ninguna opción.</summary>
    private FiltroArticulosDto? Filtro()
    {
        if (Filtros.FirstOrDefault(f => f.Invalido) is { } invalido)
        {
            Error = $"No existe \"{invalido.Valor}\" como {invalido.Nombre}.";
            return null;
        }

        return new FiltroArticulosDto(string.IsNullOrWhiteSpace(Busqueda) ? null : Busqueda.Trim(), FiltroRubro.Id, FiltroFamilia.Id, FiltroMarca.Id,
            Proveedor: FiltroProveedor.Id);
    }

    private async Task CargarArticulosAsync(int numero)
    {
        var esta = ++ultimaBusqueda;
        if (Filtro() is not { } filtro)
        {
            return;
        }

        var r = await api.BuscarArticulosAsync(filtro with { Pagina = numero, Tamano = TamanoPagina });
        if (esta != ultimaBusqueda)
        {
            return;
        }

        Error = r.Error;
        if (r.Valor is { } hallados)
        {
            (Articulos, Total, Pagina) = (hallados.Items, hallados.Total, hallados.Pagina);
        }
    }

    // ---------- Imprimir ----------

    public static IReadOnlyList<OpcionTexto> Listas { get; } =
        [new("Publico", "Público"), new("Mecanicos", "Mecánicos"), new("Mayorista", "Mayorista"), new("Todas", "Las tres")];

    /// <summary>Qué precios salen en el papel, el PDF o el Excel.</summary>
    [ObservableProperty]
    private OpcionTexto listaImpresa = Listas[0];

    /// <summary>Arranca como se muestra cada lista en la grilla: la de público con IVA y las otras sin.</summary>
    [ObservableProperty]
    private bool conIva = true;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ImprimirCommand))]
    private bool armando;

    /// <summary>Se tocó Imprimir: lo que hay que listar.</summary>
    public event Action<ListaParaImprimir>? ListadoPedido;

    partial void OnListaImpresaChanged(OpcionTexto value) => ConIva = value.Valor == "Publico";

    private bool PuedeImprimir() => !Armando;

    /// <summary>Todos los artículos del filtro, no solo la página que se ve. Los que no tienen precio no van.</summary>
    [RelayCommand(CanExecute = nameof(PuedeImprimir))]
    private async Task ImprimirAsync()
    {
        Error = null;
        if (Filtro() is not { } filtro)
        {
            return;
        }

        Armando = true;
        try
        {
            var todos = new List<ArticuloResumenDto>();
            for (var numero = 1; ; numero++)
            {
                var r = await api.BuscarArticulosAsync(filtro with { Pagina = numero, Tamano = 200 });
                if (!r.Correcto)
                {
                    Error = r.Error;
                    return;
                }

                todos.AddRange(r.Valor!.Items);
                if (r.Valor.Items.Count == 0 || todos.Count >= r.Valor.Total)
                {
                    break;
                }
            }

            // El mismo artículo no puede salir dos veces si alguien dio de alta otro mientras se traían las páginas.
            var conPrecio = todos.DistinctBy(a => a.Id).Where(a => a.Precios.PublicoNeto > 0 || a.Precios.MecanicosNeto > 0 || a.Precios.MayoristaNeto > 0).ToList();
            if (conPrecio.Count == 0)
            {
                Error = "No hay artículos con precio para imprimir con esos filtros.";
                return;
            }

            var partes = Filtros.Where(f => f.Id is not null && f != FiltroProveedor).Select(f => $"{f.Nombre} {f.Valor}").ToList();
            if (filtro.Texto is not null)
            {
                partes.Insert(0, $"búsqueda {filtro.Texto}");
            }

            ListadoPedido?.Invoke(new ListaParaImprimir(conPrecio, ListaImpresa.Valor, ConIva, string.Join(", ", partes)));
        }
        finally
        {
            Armando = false;
        }
    }

    // ---------- Tramos ----------

    public async Task IniciarAsync()
    {
        await CargarArticulosAsync(1);
        if (VeCostos)
        {
            await CargarTramosAsync();
        }

        await Llenar("rubros", FiltroRubro);
        await Llenar("familias", FiltroFamilia);
        await Llenar("marcas", FiltroMarca);
        FiltroProveedor.Cargar(((await api.ProveedoresDeArticulosAsync()).Valor ?? [])
            .Select(p => new Opcion(p.Id, VistaModelos.FiltroProveedor.Rotulo(p.Codigo, p.RazonSocial))));

        async Task Llenar(string tipo, FiltroLista filtro)
        {
            var lista = await api.ListarClasificacionAsync(tipo, inactivos: false);
            Error ??= lista.Error;
            filtro.Cargar((lista.Valor ?? []).Select(c => new Opcion(c.Id, c.Nombre)));
        }
    }

    private async Task CargarTramosAsync()
    {
        var resultado = await api.ListarTramosAsync();
        Error = resultado.Error ?? Error;
        Mostrar(resultado.Valor ?? []);
    }

    [RelayCommand(CanExecute = nameof(PuedeEditarTabla))]
    private void Agregar()
    {
        // El nuevo tramo empieza después del último, para que no choque.
        var ultimo = Filas.Select(f => f.CostoDesde ?? 0).DefaultIfEmpty(-1).Max();
        Agregar(new FilaTramo { CostoDesde = ultimo < 0 ? 0 : ultimo * 10 + (ultimo == 0 ? 100 : 0) });
        Modificado = true;
    }

    [RelayCommand(CanExecute = nameof(PuedeEditarTabla))]
    private void Quitar(FilaTramo fila)
    {
        fila.PropertyChanged -= AlCambiarFila;
        Filas.Remove(fila);
        Modificado = true;
    }

    [RelayCommand(CanExecute = nameof(PuedeGuardar))]
    private async Task GuardarAsync()
    {
        Mensaje = null;
        Ocupado = true;
        try
        {
            var tramos = Filas
                .Select(f => new TramoPrecioEditadoDto(f.Id, f.CostoDesde ?? 0, f.MargenPublico ?? 0, f.MargenMayorista ?? 0, f.MargenMecanicos ?? 0))
                .ToList();
            var resultado = await api.GuardarTramosAsync(tramos);
            Error = resultado.Error;
            if (resultado.Correcto)
            {
                Mostrar(resultado.Valor!);
                await CargarArticulosAsync(Pagina); // los precios cambiaron
                Mensaje = "Tabla guardada. Los precios de los artículos ya usan los porcentajes nuevos.";
            }
        }
        finally
        {
            Ocupado = false;
        }
    }

    [RelayCommand(CanExecute = nameof(Modificado))]
    private Task DescartarAsync()
    {
        Mensaje = null;
        Error = null;
        return CargarTramosAsync();
    }

    private bool PuedeGuardar() => PuedeEditarTabla && Modificado && !Ocupado;

    private void Mostrar(IReadOnlyList<TramoPrecioDto> tramos)
    {
        foreach (var f in Filas)
        {
            f.PropertyChanged -= AlCambiarFila;
        }

        Filas.Clear();
        foreach (var t in tramos)
        {
            Agregar(new FilaTramo { Id = t.Id, CostoDesde = t.CostoDesde, MargenPublico = t.MargenPublico, MargenMayorista = t.MargenMayorista, MargenMecanicos = t.MargenMecanicos });
        }

        Modificado = false;
    }

    private void Agregar(FilaTramo fila)
    {
        fila.PropertyChanged += AlCambiarFila;
        Filas.Add(fila);
    }

    private void AlCambiarFila(object? sender, PropertyChangedEventArgs e) => Modificado = true;
}
