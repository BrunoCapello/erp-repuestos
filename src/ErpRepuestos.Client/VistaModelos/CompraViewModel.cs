using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Compras;
using ErpRepuestos.Contratos.Inventario;
using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Domain.Compras;
using ErpRepuestos.Domain.Ventas;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Un renglón de la compra, que se edita en la grilla. Sin artículo es un gasto o servicio (flete, luz).</summary>
public sealed partial class FilaCompra : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Cargado), nameof(EsArticulo), nameof(Total))]
    private ArticuloCompraDto? articulo;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Cargado), nameof(Total))]
    private bool esConcepto;

    [ObservableProperty]
    private string codigo = "";

    /// <summary>El código que le da el proveedor, el que trae el papel.</summary>
    [ObservableProperty]
    private string codigoOrigen = "";

    /// <summary>Se buscó y no era de ningún artículo: queda para el que se cargue en este renglón.</summary>
    public string? OrigenSinArticulo { get; set; }

    partial void OnCodigoOrigenChanged(string value)
    {
        if (value.Trim() != OrigenSinArticulo)
        {
            OrigenSinArticulo = null; // se corrigió lo escrito
        }
    }

    /// <summary>Para guardar en el artículo, que con este proveedor todavía no tenía código.</summary>
    public string? OrigenNuevo => Articulo is not null && string.IsNullOrWhiteSpace(Articulo.CodigoProveedor) && CodigoOrigen.Trim() is { Length: > 0 } codigo ? codigo : null;

    [ObservableProperty]
    private string descripcion = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Total))]
    private decimal? cantidad;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Total), nameof(Diferencia), nameof(Subio), nameof(Bajo), nameof(TextoDiferencia))]
    private decimal? precio;

    /// <summary>El costo que tiene hoy, en la moneda del comprobante.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Diferencia), nameof(Subio), nameof(Bajo), nameof(TextoDiferencia))]
    private decimal? precioAnterior;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Total), nameof(Diferencia), nameof(Subio), nameof(Bajo), nameof(TextoDiferencia))]
    private decimal? bonificacion;

    /// <summary>Cuánto cambió, en %. El costo se guarda con la bonificación descontada, así que se compara igual.</summary>
    public decimal Diferencia => PrecioAnterior is > 0 and var antes && Precio is > 0 and var ahora
        ? Math.Round((ahora * (1 - (Bonificacion ?? 0) / 100m) / antes - 1) * 100, 1) : 0;

    public bool Subio => Diferencia > 0;

    public bool Bajo => Diferencia < 0;

    public string? TextoDiferencia => Diferencia == 0 ? null : $"{(Subio ? "subió" : "bajó")} {Math.Abs(Diferencia):0.#} %";

    [ObservableProperty]
    private decimal porcentajeIva = 21m;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Actualiza))]
    private bool actualizaCosto;

    /// <summary>"S": este precio pasa a ser el costo del artículo.</summary>
    public string Actualiza => ActualizaCosto ? "S" : "N";

    /// <summary>El renglón de la orden de compra que llega.</summary>
    public long? ItemOrdenId { get; set; }

    /// <summary>Ej. "OC 0000-00000012".</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TieneOrigen))]
    private string? origen;

    public bool TieneOrigen => Origen is not null;

    public bool Cargado => Articulo is not null || EsConcepto;

    public bool EsArticulo => Articulo is not null;

    public string Nombre => Articulo?.Codigo ?? Descripcion;

    public decimal Total => !Cargado ? 0 : CalculadoraComprobante.Redondear((Cantidad ?? 0) * (Precio ?? 0) * (1 - (Bonificacion ?? 0) / 100m));
}

/// <summary>Un artículo que conviene pedir, para tildar.</summary>
public sealed partial class FilaFaltante(ArticuloCompraDto dato) : ObservableObject
{
    public ArticuloCompraDto Dato { get; } = dato;

    [ObservableProperty]
    private bool elegido;

    [ObservableProperty]
    private decimal? cantidad = dato.Sugerido;
}

/// <summary>
/// Orden de compra, y factura, nota de crédito y de débito de un proveedor. El recorrido es el de la factura de venta:
/// primero el proveedor, después la grilla (código, cantidad, precio, % de bonificación) y Confirmar.
/// </summary>
public sealed partial class CompraViewModel : PestanaViewModel, IDependeDelModo
{
    private readonly IApiCompras api;
    private readonly Func<Task<decimal?>> cotizacionVigente;
    private readonly Circuito circuito;
    private FilaCompra? filaEnBusqueda;

    /// <summary>Con cuál de los dos códigos se viene cargando: el renglón siguiente arranca ahí.</summary>
    private string campoCodigo = "Codigo";

    /// <summary>Con qué cotización están los precios de la grilla (1: en pesos).</summary>
    private decimal cambioAplicado = 1;

    public CompraViewModel(IApiCompras api, TipoCompra tipo, ModoTrabajo modo, string usuario, Func<Task<decimal?>>? cotizacionVigente = null)
        : base(TituloPara(tipo), "")
    {
        this.api = api;
        this.cotizacionVigente = cotizacionVigente ?? (() => Task.FromResult<decimal?>(null));
        circuito = modo == ModoTrabajo.Negro ? Circuito.Negro : Circuito.Blanco;
        Tipo = tipo;
        Usuario = usuario;
        letra = circuito == Circuito.Negro ? "B" : "A";
        Buscador = new BuscadorCuentaViewModel(new BuscadorProveedores(api));
        Buscador.Cambio += AlElegirProveedorAsync;
        Filas.CollectionChanged += (_, e) =>
        {
            foreach (FilaCompra f in e.OldItems ?? Array.Empty<FilaCompra>())
            {
                f.PropertyChanged -= AlCambiarFila;
            }

            foreach (FilaCompra f in e.NewItems ?? Array.Empty<FilaCompra>())
            {
                f.PropertyChanged += AlCambiarFila;
            }

            Recalcular();
        };
        Filas.Add(new FilaCompra());
        Fecha = EsOrden ? DateTime.Today : null;
        FechaEntrega = EntregaHabitual(Fecha);
    }

    /// <summary>Al pedir, la entrega se espera a los dos días: es lo que venían cargando casi siempre.</summary>
    private const int DiasEntrega = 2;

    private DateTime? EntregaHabitual(DateTime? desde) => EsOrden ? desde?.AddDays(DiasEntrega) : null;

    public static string TituloPara(TipoCompra tipo) => tipo switch
    {
        TipoCompra.OrdenCompra => Titulos.OrdenCompra,
        TipoCompra.NotaCredito => Titulos.NotaCreditoProveedor,
        TipoCompra.NotaDebito => Titulos.NotaDebitoProveedor,
        _ => Titulos.FacturaProveedor,
    };

    public static IReadOnlyList<string> Letras { get; } = ["A", "B", "C", "M"];

    public static IReadOnlyList<decimal> Alicuotas => CalculadoraCompra.Alicuotas;

    public static IReadOnlyList<OpcionTexto> Condiciones { get; } = [new("CuentaCorriente", "Cuenta corriente"), new("Contado", "Contado")];

    public static IReadOnlyList<OpcionTexto> Monedas { get; } = [new("Pesos", "Pesos"), new("Dolares", "Dólares")];

    /// <summary>Pide el foco para una celda ("Codigo", "Cantidad"...) o para "Proveedor", "Numero", "Seleccion", "Lista".</summary>
    public event Action<string, FilaCompra?>? FocoPedido;

    /// <summary>Se grabó una orden de compra.</summary>
    public event Action<CompraDto>? OrdenGrabada;

    /// <summary>Se grabó una factura de contado: hay que pagarla.</summary>
    public event Action<CompraDto>? PagoPedido;

    public TipoCompra Tipo { get; }

    /// <summary>"Responsable": quien la carga.</summary>
    public string Usuario { get; }

    public bool EsOrden => Tipo == TipoCompra.OrdenCompra;

    public bool EsFactura => Tipo == TipoCompra.Factura;

    public bool EsNotaCredito => Tipo == TipoCompra.NotaCredito;

    public bool EsNota => Tipo is TipoCompra.NotaCredito or TipoCompra.NotaDebito;

    public bool LlevaNumero => !EsOrden;

    public bool PuedeMoverStock => Tipo is TipoCompra.Factura or TipoCompra.NotaCredito;

    public string TextoMueveStock => EsNotaCredito ? "Devuelve mercadería" : "Entra al stock";

    // ---------- Proveedor ----------

    public BuscadorCuentaViewModel Buscador { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HayProveedor))]
    private ProveedorDto? proveedor;

    public bool HayProveedor => Proveedor is not null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DebeAlgo), nameof(TextoLimite))]
    private SaldoProveedorDto? saldo;

    public bool DebeAlgo => Saldo is { Saldo: > 0 };

    public string TextoLimite => Saldo is null ? "—" : Saldo.LimiteCredito is { } l ? l.ToString("N2") : "Sin límite";

    // ---------- Cabecera ----------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DiscriminaIva))]
    private string letra;

    [ObservableProperty]
    private decimal? puntoVenta;

    [ObservableProperty]
    private decimal? numero;

    /// <summary>El número que va a llevar la orden de compra.</summary>
    [ObservableProperty]
    private string proximoNumero = "";

    /// <summary>La que trae el comprobante: se carga a mano, como el punto de venta y el número. En una orden es la de hoy.</summary>
    [ObservableProperty]
    private DateTime? fecha;

    [ObservableProperty]
    private DateTime? fechaRecepcion = DateTime.Today;

    [ObservableProperty]
    private DateTime? fechaVencimiento;

    [ObservableProperty]
    private DateTime? fechaImputable;

    [ObservableProperty]
    private DateTime? fechaEntrega;

    [ObservableProperty]
    private string atencion = "";

    [ObservableProperty]
    private OpcionTexto condicion = Condiciones[0];

    public ObservableCollection<string> Clases { get; } = [];

    [ObservableProperty]
    private string? clase;

    public ObservableCollection<string> CuentasContables { get; } = [];

    [ObservableProperty]
    private string? cuentaContable;

    public ObservableCollection<string> Transportes { get; } = [];

    [ObservableProperty]
    private string? transporte;

    public ObservableCollection<DepositoDto> Depositos { get; } = [];

    [ObservableProperty]
    private DepositoDto? deposito;

    [ObservableProperty]
    private bool mueveStock = true;

    [ObservableProperty]
    private string observaciones = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EsDolares), nameof(Simbolo), nameof(TotalPesos))]
    private OpcionTexto moneda = Monedas[0];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TotalPesos))]
    private decimal? cotizacion;

    public bool EsDolares => Moneda.Valor == nameof(Domain.Articulos.Moneda.Dolares);

    public string Simbolo => EsDolares ? "U$S" : "$";

    /// <summary>A y M traen el IVA aparte; en B, C y en negro el precio es final.</summary>
    public bool DiscriminaIva => CalculadoraCompra.DiscriminaIva(circuito, EsOrden ? "X" : Letra);

    // ---------- Totales ----------

    [ObservableProperty]
    private decimal? descuentoPorcentaje;

    [ObservableProperty]
    private decimal? impuestosInternos;

    [ObservableProperty]
    private decimal? percepcionIva;

    [ObservableProperty]
    private decimal? percepcionIibb;

    [ObservableProperty]
    private decimal? otros;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TotalPesos), nameof(TextoIva))]
    private TotalesCompra totales = CalculadoraCompra.Calcular(true, [], 0);

    /// <summary>Ej. "21 %: 2.100,00 · 10,5 %: 50,00".</summary>
    public string TextoIva => string.Join("  ·  ", Totales.Alicuotas.Select(a => $"{a.Porcentaje:0.##} %: {a.Iva:N2}"));

    public decimal TotalPesos => CalculadoraComprobante.Redondear(Totales.Total * (Cotizacion ?? 0));

    public int CantidadArticulos => Cargadas.Count();

    public decimal TotalCantidad => Cargadas.Sum(f => f.Cantidad ?? 0);

    // ---------- Grilla ----------

    public ObservableCollection<FilaCompra> Filas { get; } = [];

    private IEnumerable<FilaCompra> Cargadas => Filas.Where(f => f.Cargado);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DatosArticulo), nameof(TextoUltimaCompra))]
    private FilaCompra? filaActual;

    public ArticuloCompraDto? DatosArticulo => FilaActual?.Articulo;

    public string TextoUltimaCompra => DatosArticulo is not { UltimoPrecio: { } precio } a ? "Nunca se le compró a este proveedor"
        : $"Última compra a este proveedor: {(a.MonedaUltimoPrecio == "Dolares" ? "U$S" : "$")} {precio:N2} el {a.UltimaCompra:dd/MM/yyyy}";

    public ObservableCollection<ArticuloCompraDto> Resultados { get; } = [];

    [ObservableProperty]
    private ArticuloCompraDto? resultado;

    [ObservableProperty]
    private bool mostrarSeleccion;

    /// <summary>Se buscó por descripción: si no es un artículo, se puede cargar como gasto.</summary>
    [ObservableProperty]
    private bool puedeSerGasto;

    [ObservableProperty]
    private string? error;

    [ObservableProperty]
    private string? mensaje;

    [ObservableProperty]
    private bool ocupado;

    // ---------- Órdenes de compra y facturas para traer ----------

    /// <summary>Órdenes pendientes (en la factura) o facturas (en las notas) del proveedor.</summary>
    public ObservableCollection<CompraResumenDto> ParaTraer { get; } = [];

    [ObservableProperty]
    private CompraResumenDto? elegidaParaTraer;

    [ObservableProperty]
    private bool mostrarParaTraer;

    public string TituloParaTraer => EsFactura ? "Órdenes de compra que esperan mercadería" : "Factura que se corrige";

    public bool PuedeTraer => !EsOrden;

    public string TextoTraer => EsFactura ? "Órdenes" : "Traer factura";

    /// <summary>En una nota: la factura que corrige.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoOriginal))]
    private CompraDto? original;

    public string? TextoOriginal => Original is { } o ? $"Corrige {o.NumeroCompleto} del {o.Fecha:dd/MM/yyyy}" : null;

    // ---------- Faltantes ("Pedidos" en la orden de compra) ----------

    public ObservableCollection<FilaFaltante> Faltantes { get; } = [];

    [ObservableProperty]
    private bool mostrarFaltantes;

    [ObservableProperty]
    private bool soloDelProveedor = true;

    [ObservableProperty]
    private string textoFaltantes = "";

    private Task? inicio;

    public Task IniciarAsync() => inicio ??= CargarOpcionesAsync();

    private async Task CargarOpcionesAsync()
    {
        foreach (var (tabla, lista) in new[] { ("ClaseComprobante", Clases), ("CuentaContable", CuentasContables), ("Transporte", Transportes) })
        {
            lista.Clear();
            foreach (var item in (await api.ListarTablaAsync(tabla)).Valor ?? [])
            {
                lista.Add(item.Nombre);
            }
        }

        Depositos.Clear();
        foreach (var d in (await api.ListarDepositosAsync()).Valor ?? [])
        {
            Depositos.Add(d);
        }

        Deposito = Depositos.FirstOrDefault();
        Cotizacion ??= await cotizacionVigente();
        await NumerarAsync();
    }

    private async Task NumerarAsync()
    {
        if (EsOrden)
        {
            ProximoNumero = (await api.ProximaOrdenAsync()).Valor ?? "OC";
        }
    }

    private async Task AlElegirProveedorAsync(CuentaElegida cuenta)
    {
        Error = null;
        var r = await api.ProveedorAsync(cuenta.Id);
        if (!r.Correcto)
        {
            Error = r.Error;
            return;
        }

        var otro = Proveedor is { } antes && antes.Id != cuenta.Id;
        Proveedor = r.Valor;
        var datos = r.Valor!.Datos;
        Saldo = (await api.SaldoProveedorAsync(cuenta.Id)).Valor;
        Atencion = datos.Contacto ?? "";
        Condicion = Condiciones[datos.CuentaCorriente ? 0 : 1];
        Clase = Opcion(Clases, datos.ClaseComprobante);
        Transporte = Opcion(Transportes, datos.Transporte);
        if (circuito == Circuito.Blanco)
        {
            Letra = datos.CondicionIva is "Monotributo" ? "C" : "A";
        }

        Vencer();
        if (otro)
        {
            // Lo que se había traído era del proveedor anterior.
            Original = null;
            foreach (var fila in Filas.Where(f => f.TieneOrigen).ToList())
            {
                Filas.Remove(fila);
            }

            // El código de origen y el último precio cambian con el proveedor; lo que se cargó a mano queda.
            foreach (var fila in Filas.Where(f => f.EsArticulo).ToList())
            {
                if ((await api.ArticuloCompraPorCodigoAsync(fila.Codigo, cuenta.Id)).Valor is { } articulo)
                {
                    fila.Articulo = articulo;
                    fila.CodigoOrigen = articulo.CodigoProveedor ?? "";
                }
            }
        }

        FocoPedido?.Invoke(LlevaNumero ? "Numero" : "Codigo", LlevaNumero ? null : Filas.Last());
    }

    private static string? Opcion(ObservableCollection<string> opciones, string? valor)
    {
        if (valor is not null && !opciones.Contains(valor))
        {
            opciones.Add(valor);
        }

        return valor;
    }

    private void Vencer()
    {
        if (Fecha is { } f && Proveedor is { } p && LlevaNumero)
        {
            // De contado vence el mismo día. En cuenta corriente se carga a mano, salvo que el proveedor tenga un plazo cargado.
            if (Condicion.Valor == "Contado")
            {
                FechaVencimiento = f;
            }
            else if (p.Datos.DiasVencimiento is { } dias)
            {
                FechaVencimiento = f.AddDays(dias);
            }
        }
    }

    partial void OnFechaChanged(DateTime? oldValue, DateTime? newValue)
    {
        Vencer();
        if (EsOrden && FechaEntrega == EntregaHabitual(oldValue))
        {
            FechaEntrega = EntregaHabitual(newValue);
        }
    }

    partial void OnCondicionChanged(OpcionTexto value)
    {
        FechaVencimiento = null;
        Vencer();
    }

    partial void OnLetraChanged(string value) => Recalcular();

    partial void OnDescuentoPorcentajeChanged(decimal? value) => Recalcular();

    partial void OnImpuestosInternosChanged(decimal? value) => Recalcular();

    partial void OnPercepcionIvaChanged(decimal? value) => Recalcular();

    partial void OnPercepcionIibbChanged(decimal? value) => Recalcular();

    partial void OnOtrosChanged(decimal? value) => Recalcular();

    partial void OnMonedaChanged(OpcionTexto value) => Convertir();

    partial void OnCotizacionChanged(decimal? value) => Convertir();

    /// <summary>Al pasar a dólares (o corregir la cotización), los precios ya cargados se convierten.</summary>
    private void Convertir()
    {
        var nuevo = EsDolares ? Cotizacion ?? 0 : 1;
        if (nuevo <= 0 || nuevo == cambioAplicado)
        {
            return;
        }

        foreach (var fila in Cargadas)
        {
            fila.Precio = fila.Precio is { } p ? Math.Round(p * cambioAplicado / nuevo, 4) : null;
            fila.PrecioAnterior = fila.PrecioAnterior is { } a ? Math.Round(a * cambioAplicado / nuevo, 4) : null;
        }

        cambioAplicado = nuevo;
    }

    private void AlCambiarFila(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(FilaCompra.Total) or nameof(FilaCompra.PorcentajeIva))
        {
            Recalcular();
        }
    }

    private void Recalcular()
    {
        Totales = CalculadoraCompra.Calcular(DiscriminaIva,
            Cargadas.Select(f => new RenglonCompra(f.Cantidad ?? 0, f.Precio ?? 0, f.Bonificacion ?? 0, f.PorcentajeIva)).ToList(),
            DescuentoPorcentaje ?? 0, (ImpuestosInternos ?? 0) + (PercepcionIva ?? 0) + (PercepcionIibb ?? 0) + (Otros ?? 0));
        OnPropertyChanged(nameof(CantidadArticulos));
        OnPropertyChanged(nameof(TotalCantidad));
    }

    // ---------- Teclado de la grilla ----------

    private bool ControlarProveedor()
    {
        if (HayProveedor)
        {
            return true;
        }

        Error = "Primero elegí el proveedor.";
        FocoPedido?.Invoke("Proveedor", null);
        return false;
    }

    /// <summary>
    /// Enter en la celda Código. Con el renglón vacío y algo cargado va al botón Confirmar: como graba directo, un Enter de
    /// más no tiene que alcanzar.
    /// </summary>
    public async Task BuscarCodigoAsync(FilaCompra fila)
    {
        Error = Mensaje = null;
        if (!ControlarProveedor())
        {
            return;
        }

        var codigo = fila.Codigo.Trim();
        if (codigo.Length == 0)
        {
            SeguirSinCodigo(fila);
            return;
        }

        if (fila.Articulo?.Codigo == codigo)
        {
            FocoPedido?.Invoke("Cantidad", fila);
            return;
        }

        var r = await api.ArticuloCompraPorCodigoAsync(codigo, Proveedor!.Id);
        if (!r.Correcto)
        {
            Error = r.Error;
        }
        else if (r.Valor is null)
        {
            Error = $"No hay ningún artículo activo con el código {codigo}. Con Tab buscás por código de origen o por descripción.";
        }
        else
        {
            // Si primero se probó con el código de origen y no estaba, se viene cargando con ese.
            campoCodigo = fila.OrigenSinArticulo is null ? "Codigo" : "CodigoOrigen";
            UsarArticulo(fila, r.Valor);
        }
    }

    private void SeguirSinCodigo(FilaCompra fila)
    {
        if (fila.Cargado)
        {
            FocoPedido?.Invoke("Cantidad", fila);
        }
        else if (Cargadas.Any())
        {
            FocoPedido?.Invoke("Confirmar", null);
        }
    }

    /// <summary>
    /// Enter en la celda "Cód. origen": busca entre los códigos que usa este proveedor. Si no está, se carga el artículo por
    /// el código nuestro y el de origen queda guardado para la próxima.
    /// </summary>
    public async Task BuscarCodigoOrigenAsync(FilaCompra fila)
    {
        Error = Mensaje = null;
        if (!ControlarProveedor())
        {
            return;
        }

        var codigo = fila.CodigoOrigen.Trim();
        var conocido = fila.Articulo?.CodigoProveedor;
        if (codigo.Length == 0 || string.Equals(codigo, conocido?.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            fila.OrigenSinArticulo = null;
            SeguirSinCodigo(fila);
            return;
        }

        var r = await api.ArticulosPorCodigoOrigenAsync(codigo, Proveedor!.Id);
        if (!r.Correcto)
        {
            Error = r.Error;
            return;
        }

        switch (r.Valor!.Count)
        {
            case 1:
                campoCodigo = "CodigoOrigen";
                UsarArticulo(fila, r.Valor[0]);
                break;
            case > 1:
                campoCodigo = "CodigoOrigen";
                AbrirSeleccion(fila, r.Valor, gasto: false);
                break;
            case 0 when fila.OrigenNuevo is not null:
                Mensaje = $"Al confirmar, {codigo} queda como código de origen de {fila.Codigo}.";
                FocoPedido?.Invoke("Cantidad", fila);
                break;
            case 0 when fila.Articulo is not null:
                fila.CodigoOrigen = conocido!;
                Error = $"{Proveedor.RazonSocial} no tiene ningún artículo con el código {codigo}. El de {fila.Codigo} es {conocido}: se cambia en Artículos.";
                break;
            default:
                fila.OrigenSinArticulo = codigo;
                Error = $"{codigo} todavía no está en ningún artículo de {Proveedor.RazonSocial}. Cargalo por tu código o por la descripción y queda guardado para la próxima.";
                FocoPedido?.Invoke("Codigo", fila);
                break;
        }
    }

    private void AbrirSeleccion(FilaCompra fila, IReadOnlyList<ArticuloCompraDto> articulos, bool gasto)
    {
        Resultados.Clear();
        foreach (var a in articulos)
        {
            Resultados.Add(a);
        }

        filaEnBusqueda = fila;
        PuedeSerGasto = gasto;
        Resultado = Resultados[0];
        MostrarSeleccion = true;
        FocoPedido?.Invoke("Seleccion", null);
    }

    /// <summary>Enter en la celda Artículo: abre la selección. Si nada coincide, queda como gasto o servicio.</summary>
    public async Task BuscarDescripcionAsync(FilaCompra fila)
    {
        Error = null;
        if (!ControlarProveedor())
        {
            return;
        }

        var texto = fila.Descripcion.Trim();
        if (texto.Length == 0 || fila.EsConcepto || fila.Articulo?.Descripcion == texto)
        {
            if (fila.Cargado && texto.Length > 0)
            {
                FocoPedido?.Invoke("Cantidad", fila);
            }

            return;
        }

        var r = await api.BuscarArticulosCompraAsync(texto, Proveedor!.Id);
        if (!r.Correcto)
        {
            Error = r.Error;
            return;
        }

        if (r.Valor!.Count == 0)
        {
            UsarConcepto(fila);
            return;
        }

        AbrirSeleccion(fila, r.Valor, gasto: true);
    }

    [RelayCommand]
    public void ElegirArticulo()
    {
        MostrarSeleccion = false;
        if (Resultado is { } a)
        {
            UsarArticulo(filaEnBusqueda ?? Filas.Last(), a);
        }

        filaEnBusqueda = null;
    }

    /// <summary>Lo escrito no es un artículo: un flete, la luz, combustible.</summary>
    [RelayCommand]
    public void CargarComoConcepto()
    {
        MostrarSeleccion = false;
        UsarConcepto(filaEnBusqueda ?? Filas.Last());
        filaEnBusqueda = null;
    }

    public void UsarConcepto(FilaCompra fila)
    {
        if (!ControlarProveedor() || fila.Descripcion.Trim().Length == 0)
        {
            return;
        }

        var nueva = !fila.Cargado;
        fila.Articulo = null;
        fila.EsConcepto = true;
        fila.Codigo = fila.CodigoOrigen = "";
        fila.OrigenSinArticulo = null;
        fila.PrecioAnterior = null;
        fila.ActualizaCosto = false;
        if (nueva)
        {
            fila.Cantidad = EsNotaCredito ? -1 : 1;
            Extender(fila);
        }

        FilaActual = fila;
        FocoPedido?.Invoke("Cantidad", fila);
    }

    /// <summary>Esc en cualquiera de las ventanitas.</summary>
    [RelayCommand]
    public void CerrarVentanita()
    {
        var fila = filaEnBusqueda;
        MostrarSeleccion = MostrarParaTraer = MostrarFaltantes = false;
        filaEnBusqueda = null;
        FocoPedido?.Invoke(fila is null ? "Codigo" : PuedeSerGasto ? "Descripcion" : "CodigoOrigen", fila ?? Filas.Last());
    }

    public bool HayVentanita => MostrarSeleccion || MostrarParaTraer || MostrarFaltantes;

    private void UsarArticulo(FilaCompra fila, ArticuloCompraDto a)
    {
        Cargar(fila, a);
        FilaActual = fila;
        FocoPedido?.Invoke("Cantidad", fila);
    }

    private void Cargar(FilaCompra fila, ArticuloCompraDto a)
    {
        var nueva = !fila.Cargado;
        fila.EsConcepto = false;
        fila.Articulo = a;
        fila.Codigo = a.Codigo;
        var escrito = fila.OrigenSinArticulo;
        fila.CodigoOrigen = string.IsNullOrWhiteSpace(a.CodigoProveedor) ? escrito ?? "" : a.CodigoProveedor;
        if (escrito is not null)
        {
            Mensaje = fila.OrigenNuevo is not null ? $"Al confirmar, {escrito} queda como código de origen de {a.Codigo}."
                : $"{a.Codigo} ya tiene otro código de origen con este proveedor ({a.CodigoProveedor}). Si cambió, corregilo en Artículos.";
            fila.OrigenSinArticulo = null;
        }

        fila.Descripcion = a.Descripcion;
        fila.PorcentajeIva = a.PorcentajeIva;
        var costo = AMoneda(a.Costo, a.MonedaCosto);
        fila.PrecioAnterior = costo;

        // Lo que cobra este proveedor (su lista o la última compra, lo más nuevo); si no se sabe, el costo de hoy.
        fila.Precio = a.PrecioProveedor is { } precio ? AMoneda(precio, a.MonedaPrecioProveedor!) : costo;
        fila.Bonificacion = Proveedor?.Datos.Bonificacion is > 0 and var b ? b : null;
        if (nueva)
        {
            fila.Cantidad = EsNotaCredito ? -1 : 1;
            Extender(fila);
        }
    }

    private void Extender(FilaCompra fila)
    {
        if (fila == Filas.Last())
        {
            Filas.Add(new FilaCompra());
        }
    }

    private decimal? AMoneda(decimal importe, string moneda) => moneda == Moneda.Valor ? importe
        : Cotizacion is not > 0 ? null
        : Math.Round(EsDolares ? importe / Cotizacion.Value : importe * Cotizacion.Value, 4);

    /// <summary>Enter en la última celda del renglón: lo controla y pasa al siguiente.</summary>
    public void ConfirmarFila(FilaCompra fila)
    {
        Error = null;
        if (fila.Cargado && ErrorDeFila(fila) is { } problema)
        {
            Error = problema.Texto;
            FocoPedido?.Invoke(problema.Campo, fila);
            return;
        }

        FocoPedido?.Invoke(campoCodigo, fila.Cargado ? Filas.Last() : fila);
    }

    [RelayCommand]
    public void QuitarFila(FilaCompra? fila)
    {
        if (fila is not { Cargado: true })
        {
            return;
        }

        var indice = Filas.IndexOf(fila);
        Filas.Remove(fila);
        FilaActual = null;
        FocoPedido?.Invoke("Codigo", Filas[Math.Min(indice, Filas.Count - 1)]);
    }

    /// <summary>Pone "Act." en S en todos los artículos; si ya estaban todos, en N.</summary>
    [RelayCommand]
    public void TildarTodos()
    {
        var articulos = Filas.Where(f => f.EsArticulo).ToList();
        var valor = !articulos.All(f => f.ActualizaCosto);
        articulos.ForEach(f => f.ActualizaCosto = valor);
    }

    private (string Texto, string Campo)? ErrorDeFila(FilaCompra fila)
    {
        if (EsNotaCredito && fila.Cantidad > 0)
        {
            fila.Cantidad = -fila.Cantidad; // en la nota de crédito las cantidades van en negativo
        }

        if (fila.Cantidad is null or 0 || (!EsNotaCredito && fila.Cantidad < 0))
        {
            return ($"{fila.Nombre}: " + (EsNotaCredito ? "cargá la cantidad que se devuelve." : "la cantidad tiene que ser mayor a cero."), "Cantidad");
        }

        if (fila.Precio is null or < 0 || (fila.Precio == 0 && !EsOrden))
        {
            return ($"{fila.Nombre}: falta el precio.", "Precio");
        }

        return fila.Bonificacion is < 0 or > 100 ? ($"{fila.Nombre}: la bonificación va de 0 a 100 %.", "Bonificacion") : null;
    }

    // ---------- Traer una orden o una factura ----------

    /// <summary>Botón "Órdenes" en la factura, "Traer factura" en las notas (F7).</summary>
    [RelayCommand]
    public async Task ListarParaTraerAsync()
    {
        Error = null;
        if (EsOrden)
        {
            await ListarFaltantesAsync();
            return;
        }

        if (!ControlarProveedor())
        {
            return;
        }

        var r = await api.ComprasAsync(new FiltroComprasDto(EsFactura ? "OrdenCompra" : "Factura", ProveedorId: Proveedor!.Id, Pendientes: EsFactura));
        if (!r.Correcto)
        {
            Error = r.Error;
            return;
        }

        ParaTraer.Clear();
        foreach (var c in r.Valor!)
        {
            ParaTraer.Add(c);
        }

        if (ParaTraer.Count == 0)
        {
            Error = EsFactura ? $"{Proveedor.RazonSocial} no tiene órdenes de compra pendientes." : $"{Proveedor.RazonSocial} no tiene facturas cargadas.";
            return;
        }

        ElegidaParaTraer = ParaTraer[0];
        MostrarParaTraer = true;
        FocoPedido?.Invoke("Lista", null);
    }

    [RelayCommand]
    public async Task TraerElegidaAsync()
    {
        MostrarParaTraer = false;
        if (ElegidaParaTraer is { } c)
        {
            await TraerAsync(c.Id);
        }
    }

    /// <summary>Carga lo que falta llegar de una orden, o los renglones de la factura en negativo (nota de crédito).</summary>
    public async Task TraerAsync(Guid id)
    {
        Error = null;
        var r = await api.CompraAsync(id);
        if (!r.Correcto)
        {
            Error = r.Error;
            return;
        }

        var c = r.Valor!;
        if (Proveedor?.Id != c.ProveedorId)
        {
            await Buscador.ElegirAsync(new CuentaElegida(c.ProveedorId, c.ProveedorCodigo, c.RazonSocial, c.Cuit));
        }

        if (Proveedor?.Id != c.ProveedorId)
        {
            return;
        }

        if (!Cargadas.Any())
        {
            Cotizacion = c.Cotizacion ?? Cotizacion;
            Moneda = Monedas.First(m => m.Valor == c.Moneda);
        }

        Clase ??= Opcion(Clases, c.ClaseComprobante);
        Transporte ??= Opcion(Transportes, c.Transporte);
        Deposito = Depositos.FirstOrDefault(d => d.Id == c.DepositoId) ?? Deposito;
        DescuentoPorcentaje ??= c.DescuentoPorcentaje == 0 ? null : c.DescuentoPorcentaje;
        if (EsNota)
        {
            Original = c;
            Letra = c.Letra;
            if (Tipo == TipoCompra.NotaDebito)
            {
                FocoPedido?.Invoke("Numero", null);
                return; // la nota de débito lleva sus propios conceptos
            }
        }

        var faltan = new List<string>();
        foreach (var item in c.Items.Where(i => EsNota || i.Pendiente > 0))
        {
            if (EsFactura && Filas.Any(f => f.ItemOrdenId == item.Id))
            {
                continue;
            }

            ArticuloCompraDto? articulo = null;
            if (item.ArticuloId is not null)
            {
                articulo = (await api.ArticuloCompraPorCodigoAsync(item.Codigo!, c.ProveedorId)).Valor;
                if (articulo is null)
                {
                    faltan.Add(item.Codigo!);
                    continue;
                }
            }

            var fila = new FilaCompra
            {
                Articulo = articulo,
                EsConcepto = articulo is null,
                Codigo = articulo?.Codigo ?? "",
                CodigoOrigen = articulo?.CodigoProveedor ?? "",
                Descripcion = articulo?.Descripcion ?? item.Descripcion,
                Cantidad = EsNotaCredito ? -item.Cantidad : item.Pendiente,
                Precio = AMoneda(item.PrecioUnitario, c.Moneda),
                PrecioAnterior = articulo is null ? null : AMoneda(articulo.Costo, articulo.MonedaCosto),
                Bonificacion = item.Bonificacion == 0 ? null : item.Bonificacion,
                PorcentajeIva = articulo?.PorcentajeIva ?? (item.PorcentajeIva == 0 && !c.DiscriminaIva ? 21m : item.PorcentajeIva),
                ItemOrdenId = EsFactura ? item.Id : null,
                Origen = c.NumeroCompleto,
            };
            Filas.Insert(Filas.Count - 1, fila);
        }

        if (faltan.Count > 0)
        {
            Error = $"No se pudieron traer (dados de baja): {string.Join(", ", faltan)}.";
        }

        FocoPedido?.Invoke(Numero is null ? "Numero" : "Cantidad", Numero is null ? null : Filas[0]);
    }

    /// <summary>Lo que se eligió en "Generar orden de compra". Se revisa acá y se confirma.</summary>
    public async Task CargarGeneradaAsync(CuentaElegida cuenta, IReadOnlyList<(ArticuloCompraDto Articulo, decimal Cantidad)> pedidos)
    {
        await IniciarAsync(); // los precios en dólares necesitan la cotización
        await Buscador.ElegirAsync(cuenta);
        if (Proveedor?.Id != cuenta.Id)
        {
            return;
        }

        foreach (var (articulo, cantidad) in pedidos)
        {
            var fila = Filas.Last();
            Cargar(fila, articulo);
            fila.Cantidad = cantidad;
        }

        FilaActual = Filas[0];
        FocoPedido?.Invoke("Confirmar", null);
    }

    // ---------- Faltantes ----------

    /// <summary>Botón "Pedidos" en la orden: lo que pidieron los clientes o quedó bajo el mínimo.</summary>
    [RelayCommand]
    public async Task ListarFaltantesAsync()
    {
        Error = null;
        if (!ControlarProveedor())
        {
            return;
        }

        var r = await api.FaltantesAsync(Proveedor!.Id, SoloDelProveedor);
        if (!r.Correcto)
        {
            Error = r.Error;
            return;
        }

        Faltantes.Clear();
        var cargados = Cargadas.Select(f => f.Articulo?.Id).ToHashSet();
        foreach (var a in r.Valor!.Where(a => !cargados.Contains(a.Id)))
        {
            Faltantes.Add(new FilaFaltante(a) { Elegido = SoloDelProveedor });
        }

        TextoFaltantes = Faltantes.Count == 0
            ? SoloDelProveedor ? "No falta nada de lo que ya le compraste. Destildá para ver el resto." : "No falta nada."
            : $"{Faltantes.Count} artículo{(Faltantes.Count == 1 ? "" : "s")} por debajo de lo necesario";
        MostrarFaltantes = true;
    }

    partial void OnSoloDelProveedorChanged(bool value)
    {
        if (MostrarFaltantes)
        {
            _ = ListarFaltantesAsync();
        }
    }

    [RelayCommand]
    public void TraerFaltantes()
    {
        foreach (var f in Faltantes.Where(f => f is { Elegido: true, Cantidad: > 0 }))
        {
            var fila = Filas.Last();
            Cargar(fila, f.Dato);
            fila.Cantidad = f.Cantidad;
        }

        MostrarFaltantes = false;
        FocoPedido?.Invoke("Codigo", Filas.Last());
    }

    // ---------- Confirmar ----------

    /// <summary>F12.</summary>
    [RelayCommand]
    public async Task ConfirmarAsync()
    {
        Error = Mensaje = null;
        if (Ocupado || HayVentanita || !ControlarProveedor())
        {
            return;
        }

        if (!Cargadas.Any())
        {
            Error = "Cargá al menos un renglón.";
            FocoPedido?.Invoke("Codigo", Filas.Last());
            return;
        }

        foreach (var fila in Cargadas)
        {
            if (ErrorDeFila(fila) is { } problema)
            {
                Error = problema.Texto;
                FocoPedido?.Invoke(problema.Campo, fila);
                return;
            }
        }

        if (LlevaNumero && (PuntoVenta is null || Numero is not > 0))
        {
            Error = "Cargá el punto de venta y el número que trae el comprobante.";
            FocoPedido?.Invoke("Numero", null);
            return;
        }

        if (Fecha is null)
        {
            Error = LlevaNumero ? "Cargá la fecha que trae el comprobante." : "Cargá la fecha.";
            FocoPedido?.Invoke("Fecha", null);
            return;
        }

        if (LlevaNumero && !EsNotaCredito && FechaVencimiento is null)
        {
            Error = "Cargá la fecha de vencimiento que trae el comprobante.";
            FocoPedido?.Invoke("Vence", null);
            return;
        }

        Ocupado = true;
        var r = await api.GrabarCompraAsync(new NuevaCompraDto(Tipo.ToString(), Proveedor!.Id,
            Cargadas.Select(f => new NuevoItemCompraDto(f.Articulo?.Id, f.Articulo is null ? f.Descripcion : null, f.Cantidad!.Value, f.Precio!.Value, f.Bonificacion ?? 0,
                f.PorcentajeIva, f.ActualizaCosto, f.ItemOrdenId, f.OrigenNuevo)).ToList(),
            EsOrden ? null : Letra, (int?)PuntoVenta, (long?)Numero, Fecha.ADia(), FechaRecepcion.ADia(), FechaVencimiento.ADia(), FechaEntrega.ADia(), FechaImputable.ADia(),
            Deposito?.Id, Atencion, Condicion.Valor == "CuentaCorriente", Clase, CuentaContable, Transporte, Moneda.Valor, EsDolares ? Cotizacion : null, MueveStock,
            DescuentoPorcentaje ?? 0, ImpuestosInternos ?? 0, PercepcionIva ?? 0, PercepcionIibb ?? 0, Otros ?? 0, Original?.Id, Observaciones));
        Ocupado = false;
        if (!r.Correcto)
        {
            Error = r.Error;
            return;
        }

        var grabada = r.Valor!;
        await NuevoAsync();
        Mensaje = $"{grabada.NumeroCompleto} de {grabada.RazonSocial} grabada por {(grabada.Moneda == "Dolares" ? "U$S" : "$")} {grabada.Total:N2}.";
        if (EsFactura && !grabada.CuentaCorriente)
        {
            PagoPedido?.Invoke(grabada);
        }
        else if (EsOrden)
        {
            OrdenGrabada?.Invoke(grabada);
            PedirImpresion(ClaseImpreso.Compra, grabada.Id); // es para dársela al proveedor
        }
    }

    /// <summary>Empieza otra (borra lo cargado).</summary>
    [RelayCommand]
    public async Task NuevoAsync()
    {
        Error = Mensaje = null;
        Filas.Clear();
        Filas.Add(new FilaCompra());
        Buscador.Limpiar();
        Proveedor = null;
        Saldo = null;
        Original = null;
        Moneda = Monedas[0];
        Condicion = Condiciones[0];
        PuntoVenta = Numero = DescuentoPorcentaje = ImpuestosInternos = PercepcionIva = PercepcionIibb = Otros = null;
        Fecha = EsOrden ? DateTime.Today : null;
        FechaRecepcion = DateTime.Today;
        FechaVencimiento = FechaImputable = null;
        FechaEntrega = EntregaHabitual(Fecha);
        Atencion = Observaciones = "";
        Clase = CuentaContable = Transporte = null;
        MueveStock = true;
        await NumerarAsync();
        FocoPedido?.Invoke("Proveedor", null);
    }
}
