using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Compras;
using ErpRepuestos.Domain.Ventas;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Un artículo que trae el proveedor. El precio está en pesos.</summary>
public sealed class FilaProveedor(ArticuloCompraDto dato, string proveedor, decimal? precio)
{
    public ArticuloCompraDto Dato { get; } = dato;

    public string Proveedor { get; } = proveedor;

    /// <summary>null: está en dólares y no hay cotización.</summary>
    public decimal? Precio { get; } = precio;

    /// <summary>Para ordenar: "02" va antes que "10" y que "100".</summary>
    public long CodigoNumero => long.TryParse(Dato.Codigo, out var n) ? n : long.MaxValue;

    /// <summary>Lo que queda después de cumplir con los pedidos de los clientes.</summary>
    public decimal Remanente => Dato.Stock - Dato.Comprometido;
}

/// <summary>Un renglón de "Artículos a comprar".</summary>
public sealed partial class FilaAComprar(FilaProveedor origen, decimal bonificacion, decimal cantidad) : ObservableObject
{
    public FilaProveedor Origen { get; } = origen;

    public decimal Bonificacion { get; } = bonificacion;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Total))]
    private decimal cantidad = cantidad;

    public decimal Total => GenerarOrdenViewModel.Importe(Cantidad, Origen.Precio, Bonificacion);
}

/// <summary>Un renglón de "Precios de artículos por proveedor", en pesos.</summary>
public sealed partial class FilaPrecio(PrecioCompraDto dato, decimal? precio) : ObservableObject
{
    public PrecioCompraDto Dato { get; } = dato;

    public decimal? Precio { get; } = precio;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Total))]
    private decimal cantidad;

    public decimal Total => GenerarOrdenViewModel.Importe(Cantidad, Precio, Dato.Bonificacion);
}

/// <summary>
/// Generar una orden de compra: se elige el proveedor, Actualizar trae sus artículos, doble clic en uno abre los precios
/// con el foco en la cantidad y Enter lo suma a "Artículos a comprar". Confirmar pasa todo a la orden de compra.
/// </summary>
public sealed partial class GenerarOrdenViewModel : PestanaViewModel, IDependeDelModo
{
    private readonly IApiCompras api;
    private readonly IApiArticulos apiArticulos;
    private readonly Func<Task<decimal?>> cotizacionVigente;
    private decimal? cotizacion;
    private decimal bonificacion;
    private CuentaElegida? proveedor;

    public GenerarOrdenViewModel(IApiCompras api, IApiArticulos apiArticulos, Func<Task<decimal?>> cotizacionVigente)
        : base(Titulos.GenerarOrden, "")
    {
        this.api = api;
        this.apiArticulos = apiArticulos;
        this.cotizacionVigente = cotizacionVigente;
        Buscador = new BuscadorCuentaViewModel(new BuscadorProveedores(api));
        Buscador.Cambio += AlElegirProveedorAsync;
        AComprar.CollectionChanged += (_, _) => Recalcular();
    }

    public static IReadOnlyList<OpcionTexto> Stocks { get; } = [new("", "Todos"), new("BajoMinimo", "Conviene pedir"), new("SinStock", "Sin stock")];

    /// <summary>Pide el foco: "Proveedor", "Actualizar", "Lista" o "Cantidad".</summary>
    public event Action<string>? FocoPedido;

    /// <summary>Confirmar: la ventana abre la orden de compra con esto cargado.</summary>
    public event Action<CuentaElegida, IReadOnlyList<(ArticuloCompraDto Articulo, decimal Cantidad)>>? OrdenPedida;

    // ---------- Filtros ----------

    public BuscadorCuentaViewModel Buscador { get; }

    public FiltroRango<string> FiltroCodigo { get; } = new();

    public FiltroCampo FiltroDescripcion { get; } = new();

    public FiltroLista FiltroMarca { get; } = new("marca");

    public FiltroLista FiltroRubro { get; } = new("rubro");

    [ObservableProperty]
    private OpcionTexto stock = Stocks[0];

    // ---------- Los artículos del proveedor ----------

    public ObservableCollection<FilaProveedor> Filas { get; } = [];

    [ObservableProperty]
    private FilaProveedor? seleccionada;

    [ObservableProperty]
    private string resumen = "Elegí el proveedor y tocá Actualizar.";

    [ObservableProperty]
    private string? error;

    [ObservableProperty]
    private string? mensaje;

    [ObservableProperty]
    private bool ocupado;

    // ---------- Artículos a comprar ----------

    public ObservableCollection<FilaAComprar> AComprar { get; } = [];

    [ObservableProperty]
    private FilaAComprar? seleccionadaAComprar;

    /// <summary>En pesos y sin IVA: el IVA lo suma la orden.</summary>
    public decimal Total => AComprar.Sum(f => f.Total);

    public decimal TotalCantidad => AComprar.Sum(f => f.Cantidad);

    // ---------- Precios de artículos por proveedor ----------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MostrarPrecios))]
    private FilaProveedor? enPrecios;

    public bool MostrarPrecios => EnPrecios is not null;

    public ObservableCollection<FilaPrecio> Precios { get; } = [];

    public ObservableCollection<DemandaMesDto> Demanda { get; } = [];

    public decimal PromedioDemanda => Demanda.Count == 0 ? 0 : Math.Round(Demanda.Average(d => d.Cantidad), 2);

    /// <summary>De cuántos meses se ve la demanda.</summary>
    [ObservableProperty]
    private decimal? meses = 3;

    [ObservableProperty]
    private decimal? cantidadAComprar;

    [ObservableProperty]
    private string? errorCantidad;

    public static decimal Importe(decimal cantidad, decimal? precio, decimal bonificacion) =>
        CalculadoraComprobante.Redondear(cantidad * (precio ?? 0) * (1 - bonificacion / 100m));

    public async Task IniciarAsync()
    {
        foreach (var (tipo, filtro) in new[] { ("marcas", FiltroMarca), ("rubros", FiltroRubro) })
        {
            filtro.Cargar(((await apiArticulos.ListarClasificacionAsync(tipo, inactivos: false)).Valor ?? []).Select(c => new Opcion(c.Id, c.Nombre)));
        }
    }

    private Task AlElegirProveedorAsync(CuentaElegida cuenta)
    {
        Error = Mensaje = null;
        if (proveedor is { } antes && antes.Id != cuenta.Id)
        {
            if (AComprar.Count > 0)
            {
                // Una orden es para un solo proveedor.
                (Buscador.Elegida, Buscador.Codigo, Buscador.RazonSocial) = (antes, antes.Codigo, antes.RazonSocial);
                Error = $"Ya hay artículos de {antes.RazonSocial} en la orden. Confirmala, o tocá Nuevo para empezar con otro proveedor.";
                return Task.CompletedTask;
            }

            Filas.Clear();
        }

        proveedor = cuenta;
        Resumen = "Tocá Actualizar para ver sus artículos.";
        FocoPedido?.Invoke("Actualizar");
        return Task.CompletedTask;
    }

    /// <summary>F5 o Enter en un filtro.</summary>
    [RelayCommand]
    public async Task ActualizarAsync()
    {
        Error = Mensaje = null;
        if (proveedor is not { } p)
        {
            Error = "Primero elegí el proveedor.";
            FocoPedido?.Invoke("Proveedor");
            return;
        }

        long? desde = null, hasta = null;
        if (!FiltroCodigo.Vacio() && (!Leer(FiltroCodigo.Desde, ref desde) || !Leer(FiltroCodigo.Hasta, ref hasta)))
        {
            Error = "Los códigos desde y hasta tienen que ser números.";
            return;
        }

        if (new[] { FiltroMarca, FiltroRubro }.FirstOrDefault(f => f.Invalido) is { } invalido)
        {
            Error = $"No hay ninguna opción de {invalido.Nombre} que se llame \"{invalido.Valor}\".";
            return;
        }

        Ocupado = true;
        cotizacion = await cotizacionVigente();
        var ficha = await api.ProveedorAsync(p.Id);
        bonificacion = ficha.Valor?.Datos.Bonificacion ?? 0;
        var r = await api.ArticulosDelProveedorAsync(new FiltroArticulosProveedorDto(p.Id, desde, hasta, FiltroDescripcion.Valor, FiltroMarca.Id, FiltroRubro.Id, Stock.Valor));
        Ocupado = false;
        if (!r.Correcto)
        {
            Error = r.Error;
            return;
        }

        Filas.Clear();
        foreach (var a in r.Valor!)
        {
            Filas.Add(new FilaProveedor(a, p.RazonSocial, a.PrecioProveedor is { } precio ? APesos(precio, a.MonedaPrecioProveedor!) : APesos(a.Costo, a.MonedaCosto)));
        }

        Seleccionada = Filas.FirstOrDefault();
        Resumen = Filas.Count == 0
            ? $"No hay artículos de {p.RazonSocial} con esos filtros. El proveedor se le asigna al artículo en Artículos, solapa Proveedores."
            : $"{Filas.Count} artículo{(Filas.Count == 1 ? "" : "s")}. Doble clic o Enter para agregar a la orden.";
        if (cotizacion is not > 0 && Filas.Any(f => f.Precio is null))
        {
            Error = "Hay precios en dólares y falta cargar la cotización: no se pueden pasar a pesos.";
        }

        if (Filas.Count > 0)
        {
            FocoPedido?.Invoke("Lista");
        }
    }

    private static bool Leer(string? texto, ref long? valor)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return true;
        }

        var correcto = long.TryParse(texto.Trim(), out var n);
        valor = n;
        return correcto;
    }

    private decimal? APesos(decimal importe, string moneda) => moneda == "Pesos" ? importe : cotizacion is > 0 ? Math.Round(importe * cotizacion.Value, 4) : null;

    /// <summary>Doble clic o Enter en un artículo de la lista.</summary>
    [RelayCommand]
    public Task AbrirPreciosAsync() => Seleccionada is { } fila ? AbrirPreciosAsync(fila) : Task.CompletedTask;

    /// <summary>Doble clic o Enter en uno ya cargado: se corrige la cantidad.</summary>
    public Task CorregirAsync() => SeleccionadaAComprar is { } fila ? AbrirPreciosAsync(fila.Origen) : Task.CompletedTask;

    private async Task AbrirPreciosAsync(FilaProveedor fila)
    {
        Error = Mensaje = ErrorCantidad = null;
        EnPrecios = fila;
        CantidadAComprar = Cargada(fila)?.Cantidad ?? 0;
        await CargarPreciosAsync();
        FocoPedido?.Invoke("Cantidad");
    }

    private FilaAComprar? Cargada(FilaProveedor fila) => AComprar.FirstOrDefault(f => f.Origen.Dato.Id == fila.Dato.Id);

    private async Task CargarPreciosAsync()
    {
        if (EnPrecios is not { } fila)
        {
            return;
        }

        var r = await api.PreciosArticuloAsync(fila.Dato.Id, (int)(Meses ?? 3));
        if (EnPrecios != fila)
        {
            return; // se cerró mientras llegaba
        }

        Precios.Clear();
        Demanda.Clear();
        ErrorCantidad = r.Error;
        foreach (var p in (r.Valor?.Precios ?? []).OrderByDescending(p => p.ProveedorId == proveedor?.Id)) // primero el de la orden
        {
            Precios.Add(new FilaPrecio(p, APesos(p.Precio, p.Moneda)) { Cantidad = CantidadAComprar ?? 0 });
        }

        foreach (var d in r.Valor?.Demanda ?? [])
        {
            Demanda.Add(d);
        }

        OnPropertyChanged(nameof(PromedioDemanda));
    }

    partial void OnMesesChanged(decimal? value) => _ = CargarPreciosAsync();

    partial void OnCantidadAComprarChanged(decimal? value)
    {
        foreach (var p in Precios)
        {
            p.Cantidad = value ?? 0;
        }
    }

    /// <summary>Enter en la cantidad, o Aceptar.</summary>
    [RelayCommand]
    public void AceptarCantidad()
    {
        if (EnPrecios is not { } fila)
        {
            return;
        }

        if (CantidadAComprar is not > 0)
        {
            ErrorCantidad = "Indicá cuántos vas a comprar. Esc para no agregarlo.";
            FocoPedido?.Invoke("Cantidad");
            return;
        }

        if (Cargada(fila) is { } cargada)
        {
            cargada.Cantidad = CantidadAComprar.Value;
            Recalcular();
        }
        else
        {
            AComprar.Add(new FilaAComprar(fila, bonificacion, CantidadAComprar.Value));
        }

        SeleccionadaAComprar = Cargada(fila);
        CerrarPrecios();
    }

    /// <summary>Esc: no lo agrega.</summary>
    [RelayCommand]
    public void CerrarPrecios()
    {
        EnPrecios = null;
        FocoPedido?.Invoke("Lista");
    }

    /// <summary>Supr en "Artículos a comprar".</summary>
    [RelayCommand]
    public void Quitar(FilaAComprar? fila)
    {
        if ((fila ?? SeleccionadaAComprar) is { } f)
        {
            AComprar.Remove(f);
        }
    }

    private void Recalcular()
    {
        OnPropertyChanged(nameof(Total));
        OnPropertyChanged(nameof(TotalCantidad));
    }

    /// <summary>F12. No graba: abre la orden de compra con todo cargado, para revisarla y confirmarla ahí.</summary>
    [RelayCommand]
    public void Confirmar()
    {
        Error = Mensaje = null;
        if (MostrarPrecios)
        {
            return;
        }

        if (proveedor is null || AComprar.Count == 0)
        {
            Error = "Todavía no hay artículos a comprar. Doble clic en uno de la lista para agregarlo.";
            return;
        }

        OrdenPedida?.Invoke(proveedor, AComprar.Select(f => (f.Origen.Dato, f.Cantidad)).ToList());
    }

    /// <summary>La orden ya se grabó: esto quedó hecho.</summary>
    public void AlGrabar(CompraDto orden)
    {
        if (orden.ProveedorId == proveedor?.Id && AComprar.Count > 0)
        {
            Nuevo();
            Mensaje = $"{orden.NumeroCompleto} de {orden.RazonSocial} grabada.";
        }
    }

    [RelayCommand]
    public void Nuevo()
    {
        Error = Mensaje = null;
        EnPrecios = null;
        proveedor = null;
        AComprar.Clear();
        Filas.Clear();
        Buscador.Limpiar();
        FiltroCodigo.Todos = FiltroDescripcion.Todos = FiltroMarca.Todos = FiltroRubro.Todos = true;
        Stock = Stocks[0];
        Resumen = "Elegí el proveedor y tocá Actualizar.";
        FocoPedido?.Invoke("Proveedor");
    }
}
