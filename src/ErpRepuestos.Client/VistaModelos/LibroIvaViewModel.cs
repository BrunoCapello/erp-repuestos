using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Ventas;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>
/// Libro IVA de ventas o de compras: las facturas y notas del período con sus impuestos por separado, los totales y un
/// resumen por alícuota y por comprobante. Se exporta a Excel para el contador.
/// </summary>
public sealed partial class LibroIvaViewModel : PestanaViewModel, IExportable, IDependeDelModo
{
    private static readonly OpcionTexto Todos = new("", "Todos");
    private static readonly OpcionTexto Todas = new("", "Todas");

    private readonly Func<FiltroLibroIvaDto, Task<ResultadoApi<LibroIvaDto>>> buscar;
    private readonly Func<LibroIvaViewModel, Task> cargarListas;

    public LibroIvaViewModel(IApiVentas api, IApiClientes? apiClientes = null, IApiStock? apiStock = null)
        : base(Titulos.LibroIvaVentas, "")
    {
        buscar = api.LibroIvaVentasAsync;
        cargarListas = async libro =>
        {
            foreach (var v in (await api.VendedoresAsync()).Valor ?? [])
            {
                libro.Vendedores.Add(new OpcionTexto(v.Usuario, v.Nombre));
            }

            foreach (var z in (await api.ListarTablaAsync("Zona")).Valor ?? [])
            {
                libro.Zonas.Add(new OpcionTexto(z.Nombre, z.Nombre));
            }

            if (apiClientes is not null && (await apiClientes.LugaresClientesAsync()).Valor is { } lugares)
            {
                lugares.Provincias.ToList().ForEach(libro.Provincias.Add);
                lugares.Localidades.ToList().ForEach(libro.Localidades.Add);
            }

            if (apiStock is not null)
            {
                libro.Agregar((await apiStock.ListarDepositosAsync()).Valor);
            }
        };
    }

    public LibroIvaViewModel(IApiCompras api)
        : base(Titulos.LibroIvaCompras, "")
    {
        DeCompras = true;
        buscar = api.LibroIvaComprasAsync;
        cargarListas = async libro => libro.Agregar((await api.ListarDepositosAsync()).Valor);
    }

    public bool DeCompras { get; }

    public string Cuenta => DeCompras ? "Proveedor" : "Cliente";

    public IReadOnlyList<OpcionTexto> Tipos { get; } =
        [Todos, new("Factura", "Facturas"), new("NotaCredito", "Notas de crédito"), new("NotaDebito", "Notas de débito")];

    public IReadOnlyList<OpcionTexto> Letras => DeCompras
        ? [Todas, new("A", "A"), new("B", "B"), new("C", "C"), new("M", "M")]
        : [Todas, new("A", "A"), new("B", "B")];

    public IReadOnlyList<OpcionTexto> Condiciones { get; } =
        [Todos, new("Contado", "Contado"), new("CuentaCorriente", "Cuenta corriente")];

    public ObservableCollection<OpcionTexto> Zonas { get; } = [Todas];

    public ObservableCollection<OpcionTexto> Vendedores { get; } = [Todos];

    public ObservableCollection<OpcionTexto> Depositos { get; } = [Todos];

    public ObservableCollection<string> Provincias { get; } = [];

    public ObservableCollection<string> Localidades { get; } = [];

    [ObservableProperty]
    private DateTime? desde = PrimeroDelMes;

    [ObservableProperty]
    private DateTime? hasta = DateTime.Today;

    [ObservableProperty]
    private string titular = "";

    [ObservableProperty]
    private OpcionTexto tipo = Todos;

    [ObservableProperty]
    private OpcionTexto letra = Todas;

    [ObservableProperty]
    private OpcionTexto condicion = Todos;

    [ObservableProperty]
    private string? provincia = "";

    [ObservableProperty]
    private string? localidad = "";

    [ObservableProperty]
    private OpcionTexto zona = Todas;

    [ObservableProperty]
    private OpcionTexto vendedor = Todos;

    [ObservableProperty]
    private OpcionTexto deposito = Todos;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Filas), nameof(Renglones), nameof(SinDatos))]
    private LibroIvaDto? resultado;

    [ObservableProperty]
    private string? error;

    /// <summary>0 el libro, 1 el resumen, 2 por provincia, 3 el detalle de gastos (solo compras).</summary>
    [ObservableProperty]
    private int solapa;

    public IReadOnlyList<RenglonLibroIvaDto> Filas => Resultado?.Renglones ?? [];

    public int Renglones => Filas.Count;

    public bool SinDatos => Resultado is { Renglones.Count: 0 };

    private static DateTime PrimeroDelMes => new(DateTime.Today.Year, DateTime.Today.Month, 1);

    public async Task IniciarAsync()
    {
        await BuscarAsync();
        await cargarListas(this);
    }

    private int ultimaBusqueda;

    [RelayCommand]
    public async Task BuscarAsync()
    {
        Error = null;
        if (Desde is null || Hasta is null)
        {
            Error = "Poné las dos fechas.";
            return;
        }

        if (Desde > Hasta)
        {
            Error = "La fecha desde es posterior a la fecha hasta.";
            return;
        }

        var pedido = ++ultimaBusqueda;
        var r = await buscar(new FiltroLibroIvaDto(Desde.ADia(), Hasta.ADia(), Titular, Tipo.Valor, Letra.Valor, Condicion.Valor,
            Provincia, Localidad, Zona.Valor, Vendedor.Valor, Guid.TryParse(Deposito.Valor, out var id) ? id : null));
        if (pedido != ultimaBusqueda)
        {
            return; // Ya se pidió otra: esta respuesta es vieja.
        }

        Error = r.Error;
        if (r.Correcto)
        {
            Resultado = r.Valor;
        }
    }

    /// <summary>Botones "Este mes" y "Mes pasado".</summary>
    [RelayCommand]
    public async Task PeriodoAsync(string cual)
    {
        (Desde, Hasta) = cual == "MesPasado" ? (PrimeroDelMes.AddMonths(-1), PrimeroDelMes.AddDays(-1)) : (PrimeroDelMes, DateTime.Today);
        await BuscarAsync();
    }

    [RelayCommand]
    public async Task LimpiarAsync()
    {
        Titular = "";
        Provincia = Localidad = "";
        Tipo = Condicion = Vendedor = Deposito = Todos;
        Letra = Zona = Todas;
        await BuscarAsync();
    }

    public TablaExportable? Exportar()
    {
        if (Resultado is not { } r)
        {
            return null;
        }

        if (Solapa == 1)
        {
            return new(Titulo + " - resumen", ["Concepto", "Comprobantes", "Neto", "IVA", "Total"],
                r.PorAlicuota.Concat(r.PorComprobante).Select(x => new object?[] { x.Nombre, x.Cantidad, x.Neto, x.Iva, x.Total }).ToList());
        }

        if (Solapa == 2)
        {
            // En ventas no hay gastos: queda una sola columna de neto.
            object?[] Provincia(string nombre, int cantidad, decimal mercaderia, decimal gastos, decimal iva, decimal percepcion, decimal total) =>
                [nombre, cantidad, .. DeCompras ? new object?[] { mercaderia, gastos } : [], mercaderia + gastos, iva, .. DeCompras ? new object?[] { percepcion } : [], total];
            var p = r.PorProvincia;
            return new(Titulo + " - por provincia",
                ["Provincia", "Comprobantes", .. DeCompras ? new[] { "Mercadería", "Gastos" } : [], "Neto", "IVA", .. DeCompras ? new[] { "Perc. IIBB" } : [], "Total"],
                [.. p.Select(x => Provincia(x.Provincia, x.Cantidad, x.Mercaderia, x.Gastos, x.Iva, x.PercepcionIibb, x.Total)),
                    Provincia("TOTAL", p.Sum(x => x.Cantidad), p.Sum(x => x.Mercaderia), p.Sum(x => x.Gastos), p.Sum(x => x.Iva), p.Sum(x => x.PercepcionIibb), p.Sum(x => x.Total))]);
        }

        if (Solapa == 3)
        {
            return new(Titulo + " - gastos", ["Fecha", "T.C.", "Número", "Proveedor", "Provincia", "Cuenta", "Detalle", "Neto"],
                [.. r.Gastos.Select(g => new object?[] { g.Fecha, g.Tipo, g.Numero, g.RazonSocial, g.Provincia, g.Cuenta, g.Detalle, g.Neto }),
                    [null, null, null, "TOTAL", null, null, null, r.Gastos.Sum(g => g.Neto)]]);
        }

        object?[] Fila(ImportesIvaDto i, params object?[] datos) =>
            [.. datos, i.Neto, i.Exento, i.Iva21, i.Iva105, i.Iva27, i.ImpuestosInternos, i.PercepcionIva, i.PercepcionIibb, i.Otros, i.Total];
        return new(Titulo,
            ["Fecha", "T.C.", "Número", "Código", Cuenta, "CUIT", "Condición IVA", "Provincia", "Neto", "Exentas", "IVA 21 %", "IVA 10,5 %", "IVA 27 %",
                "Imp. internos", "Perc. IVA", "Perc. IIBB", "Otros", "Total"],
            [.. r.Renglones.Select(x => Fila(x.Importes, x.Fecha, x.Tipo, x.Numero, x.Codigo, x.RazonSocial, x.Cuit, x.CondicionIva, x.Provincia)),
                Fila(r.Totales, null, null, null, null, "TOTAL", null, null, null)]);
    }

    private void Agregar(IReadOnlyList<Contratos.Inventario.DepositoDto>? depositos)
    {
        foreach (var d in depositos ?? [])
        {
            Depositos.Add(new OpcionTexto(d.Id.ToString(), d.Nombre));
        }
    }
}
