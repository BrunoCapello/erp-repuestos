using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Clientes;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Domain.Clientes;
using ErpRepuestos.Domain.Configuracion;
using ErpRepuestos.Domain.Ventas;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>
/// Un renglón de la grilla, que se edita en el lugar: código (o descripción), cantidad, % de bonificación y precio.
/// La grilla siempre termina en un renglón vacío, donde se carga el artículo siguiente.
/// </summary>
public sealed partial class RenglonVenta : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Cargado), nameof(Total), nameof(AnchoBusqueda))]
    private ArticuloVentaDto? articulo;

    /// <summary>Nota de débito: un concepto sin artículo (ej. "Intereses por mora"). Lleva IVA al 21 %.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Cargado), nameof(Total), nameof(AnchoBusqueda))]
    private bool esConcepto;

    /// <summary>Lo que se escribe para buscar: código propio, código de origen o descripción. Con el artículo cargado, su código.</summary>
    [ObservableProperty]
    private string codigo = "";

    /// <summary>La del artículo, o el concepto de la nota de débito, que se escribe.</summary>
    [ObservableProperty]
    private string descripcion = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Total))]
    private decimal? cantidad;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Total))]
    private decimal? bonificacion;

    /// <summary>Precio que se ve (con IVA en factura B y presupuesto; sin IVA en factura A). Se puede pisar a mano.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Total))]
    private decimal? precioUnitario;

    /// <summary>Renglón de la nota de pedido o del remito que se está facturando.</summary>
    public long? ItemOrigenId { get; set; }

    /// <summary>Ej. "Nota de pedido NP 0001-00000012".</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TieneOrigen))]
    private string? origen;

    public bool TieneOrigen => Origen is not null;

    public bool Cargado => Articulo is not null || EsConcepto;

    /// <summary>En el renglón vacío, la celda donde se busca ocupa también la columna de la descripción.</summary>
    public int AnchoBusqueda => Cargado ? 1 : 2;

    public string Nombre => Articulo?.Codigo ?? Descripcion;

    public AlicuotaIva Alicuota => Articulo is null ? AlicuotaIva.General : Enum.Parse<AlicuotaIva>(Articulo.AlicuotaIva);

    public decimal Total => !Cargado ? 0
        : CalculadoraComprobante.Redondear((Cantidad ?? 0) * (PrecioUnitario ?? 0) * (1 - (Bonificacion ?? 0) / 100m));
}

/// <summary>"Otras cuentas": un importe que va a otra cuenta contable y se suma al total.</summary>
public sealed partial class RenglonCuenta : ObservableObject
{
    [ObservableProperty]
    private string cuenta = "";

    [ObservableProperty]
    private decimal? importe;
}

/// <summary>Un campo dinámico del comprobante: el nombre sale de las tablas auxiliares y acá se carga el valor.</summary>
public sealed partial class ValorCampo(string nombre) : ObservableObject
{
    public string Nombre { get; } = nombre;

    [ObservableProperty]
    private string valor = "";
}

/// <summary>Opción del combo Comprobante: "Factura contado" o "Factura cuenta corriente".</summary>
public sealed record OpcionCondicion(CondicionVenta Valor, string Texto)
{
    public override string ToString() => Texto;
}

/// <summary>
/// Factura, presupuesto, nota de crédito, nota de pedido o remito, con el recorrido del sistema anterior (F4).
/// Cabecera: cliente (código + Enter, o Tab a razón social y elegir de la lista), comprobante (contado o cuenta
/// corriente), vendedor, lista de precios y fechas. Después se carga directo en la grilla: código, código de origen o
/// descripción + Enter (si hay más de uno se elige con flechas + Enter), cantidad, % de bonificación y Enter para el
/// renglón siguiente.
/// Confirmar abre el cobro (Movimientos de caja) en la factura contado; la cuenta corriente, la nota de pedido y el
/// remito se graban directo.
/// </summary>
public sealed partial class FacturacionViewModel : PestanaViewModel, IDependeDelModo
{
    public static IReadOnlyList<OpcionTexto> Listas => ClientesViewModel.Listas;

    private readonly IApiVentas api;
    private readonly IApiArticulos? apiArticulos;

    /// <summary>Mientras se pone el cliente, el cambio de lista no vuelve a pedir los precios.</summary>
    private bool cargandoCliente;

    public FacturacionViewModel(IApiVentas api, Sesion sesion, ModoTrabajo modo, TipoComprobante tipo, IApiArticulos? apiArticulos = null)
        : base(TituloPara(modo, tipo), "")
    {
        this.api = api;
        this.apiArticulos = apiArticulos;
        Modo = modo;
        Tipo = tipo;
        Usuario = sesion.Usuario;
        Renglones.CollectionChanged += (_, e) =>
        {
            foreach (RenglonVenta r in e.OldItems ?? Array.Empty<RenglonVenta>())
            {
                r.PropertyChanged -= AlCambiarRenglon;
            }

            foreach (RenglonVenta r in e.NewItems ?? Array.Empty<RenglonVenta>())
            {
                r.PropertyChanged += AlCambiarRenglon;
            }

            Recalcular();
        };
        Renglones.Add(new RenglonVenta());
        // El presupuesto también dice "Factura contado" o "Factura cuenta corriente", como en el sistema anterior.
        var nombre = tipo == TipoComprobante.Factura ? "Factura" : Titulo;
        Condiciones = SinCobro ? [] :
        [
            new(CondicionVenta.Contado, $"{nombre} contado"),
            new(CondicionVenta.CuentaCorriente, $"{nombre} cuenta corriente"),
        ];
        condicionElegida = Condiciones.FirstOrDefault();
        Pendientes.Aceptado += TraerElegidos;
        Pendientes.Cancelado += CancelarPendientes;
    }

    public static string TituloPara(ModoTrabajo modo, TipoComprobante tipo) =>
        tipo.Nombre(modo == ModoTrabajo.Negro ? Circuito.Negro : Circuito.Blanco);

    /// <summary>
    /// Pide que la vista lleve el foco a un campo: "Cliente", "RazonSocial", "Coincidencias", "Vendedor", "Seleccion",
    /// "Pendientes", "Facturas", "Cobro", o una celda del renglón: "Codigo", "Descripcion", "Cantidad", "Bonificacion".
    /// </summary>
    public event Action<string, RenglonVenta?>? FocoPedido;

    public ModoTrabajo Modo { get; }

    public TipoComprobante Tipo { get; }

    public string Usuario { get; }

    /// <summary>Presupuesto: fondo negro, como en el sistema anterior.</summary>
    public bool EsNegro => Modo == ModoTrabajo.Negro;

    public bool EsNotaCredito => Tipo == TipoComprobante.NotaCredito;

    /// <summary>Nota de pedido y remito: Confirmar graba directo, sin cobro.</summary>
    public bool SinCobro => Tipo.EsPendienteDeFacturar();

    public bool MuestraCondicion => !SinCobro;

    /// <summary>Solo la factura (o el presupuesto) trae notas de pedido y remitos.</summary>
    public bool PuedeTraerPendientes => Tipo == TipoComprobante.Factura;

    /// <summary>"Genera remito" va en la factura: el remito sale ya facturado, para acompañar la mercadería.</summary>
    public bool PuedeGenerarRemito => Tipo == TipoComprobante.Factura && !EsNegro;

    /// <summary>Los bultos van en el remito: el que se hace solo o el que genera la factura.</summary>
    public bool LlevaBultos => Tipo == TipoComprobante.Remito || (PuedeGenerarRemito && GeneraRemito);

    public DateTime FechaComprobante { get; } = DateTime.Today;

    public string Fecha => FechaComprobante.ToString("dd/MM/yyyy");

    /// <summary>Se carga al abrir la pestaña: los vendedores.</summary>
    public async Task IniciarAsync()
    {
        var resultado = await api.VendedoresAsync();
        if (!resultado.Correcto)
        {
            return;
        }

        Vendedores.Clear();
        foreach (var v in resultado.Valor!)
        {
            Vendedores.Add(v);
        }

        VendedorElegido ??= Vendedores.FirstOrDefault(v => v.Usuario.Equals(Usuario, StringComparison.OrdinalIgnoreCase));
        await Task.WhenAll(CargarCotizacionAsync(), CargarTablasAsync());
    }

    // ---------- Clase, cuenta contable, transporte, otras cuentas y campos dinámicos (tablas auxiliares) ----------

    public ObservableCollection<string> Clases { get; } = [];

    public ObservableCollection<string> Cuentas { get; } = [];

    public ObservableCollection<string> Transportes { get; } = [];

    [ObservableProperty]
    private string? claseElegida;

    [ObservableProperty]
    private string? cuentaElegida;

    [ObservableProperty]
    private string? transporteElegido;

    private string? clasePorDefecto;
    private string? cuentaPorDefecto;
    private string? transportePorDefecto;

    public ObservableCollection<ValorCampo> CamposDinamicos { get; } = [];

    public bool HayCamposDinamicos => CamposDinamicos.Count > 0;

    public ObservableCollection<RenglonCuenta> OtrasCuentas { get; } = [];

    public decimal TotalOtrasCuentas => OtrasCuentas.Sum(o => o.Importe ?? 0);

    private async Task CargarTablasAsync()
    {
        clasePorDefecto = await CargarTablaAsync(nameof(TipoTabla.ClaseComprobante), Clases);
        cuentaPorDefecto = await CargarTablaAsync(nameof(TipoTabla.CuentaContable), Cuentas);
        transportePorDefecto = await CargarTablaAsync(nameof(TipoTabla.Transporte), Transportes);
        var campos = await api.ListarTablaAsync(nameof(TipoTabla.CampoDinamico));
        CamposDinamicos.Clear();
        foreach (var c in campos.Valor ?? [])
        {
            CamposDinamicos.Add(new ValorCampo(c.Nombre));
        }

        OnPropertyChanged(nameof(HayCamposDinamicos));
        ClaseElegida ??= clasePorDefecto;
        CuentaElegida ??= cuentaPorDefecto;
        TransporteElegido ??= transportePorDefecto;
    }

    /// <summary>Llena el combo y devuelve la opción por defecto.</summary>
    private async Task<string?> CargarTablaAsync(string tipo, ObservableCollection<string> destino)
    {
        var resultado = await api.ListarTablaAsync(tipo);
        destino.Clear();
        foreach (var o in resultado.Valor ?? [])
        {
            destino.Add(o.Nombre);
        }

        return resultado.Valor?.FirstOrDefault(o => o.PorDefecto)?.Nombre;
    }

    [RelayCommand]
    public void AgregarCuenta()
    {
        var nueva = new RenglonCuenta();
        nueva.PropertyChanged += (_, _) => Recalcular();
        OtrasCuentas.Add(nueva);
    }

    [RelayCommand]
    public void QuitarCuenta(RenglonCuenta? cuenta)
    {
        if (cuenta is not null && OtrasCuentas.Remove(cuenta))
        {
            Recalcular();
        }
    }

    // ---------- Nota de pedido: entrega y prioridad ----------

    public bool EsNotaPedido => Tipo == TipoComprobante.NotaPedido;

    public bool MuestraVencimiento => !EsNotaPedido;

    [ObservableProperty]
    private DateTime? fechaEntrega;

    [ObservableProperty]
    private int? prioridad;

    private async Task CargarCotizacionAsync()
    {
        if (Cotizacion is null && apiArticulos is not null)
        {
            var vigente = await apiArticulos.CotizacionVigenteAsync();
            Cotizacion = vigente.Valor?.Valor;
        }
    }

    // ---------- Cliente ----------

    [ObservableProperty]
    private string codigoCliente = "";

    [ObservableProperty]
    private string razonSocial = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Letra), nameof(PreciosConIva), nameof(TextoCliente), nameof(TextoCondicionIva),
        nameof(TextoIva), nameof(MuestraIva), nameof(PuedeCuentaCorriente), nameof(ObservacionesCliente), nameof(TextoAjusteCliente),
        nameof(TextoDireccion), nameof(TextoTelefono), nameof(TextoCuit))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmarCommand))]
    [NotifyPropertyChangedFor(nameof(AvisoCuenta), nameof(PuedeCambiarLista), nameof(PuedeCambiarVendedor), nameof(PuedeCambiarTransporte))]
    private ClienteDto? cliente;

    public ObservableCollection<ClienteResumenDto> Coincidencias { get; } = [];

    [ObservableProperty]
    private ClienteResumenDto? coincidenciaElegida;

    [ObservableProperty]
    private bool mostrarCoincidencias;

    public string Letra => Cliente is null ? "" : Tipo == TipoComprobante.Remito ? "R" : EsNegro || Tipo == TipoComprobante.NotaPedido ? "X" : TipoComprobanteExtensiones.Letra(Enum.Parse<CondicionIva>(Cliente.CondicionIva));

    public bool PreciosConIva => Cliente is null || CalculadoraComprobante.PreciosConIva(
        EsNegro ? Circuito.Negro : Circuito.Blanco, TipoComprobanteExtensiones.Letra(Enum.Parse<CondicionIva>(Cliente.CondicionIva)));

    public string TextoCliente => Cliente is null ? "" : $"{Cliente.Codigo} · {Cliente.RazonSocial}";

    public string TextoCondicionIva => Cliente is null ? "" : ClientesViewModel.NombreCondicion(Cliente.CondicionIva);

    /// <summary>El descuento o recargo fijo del cliente, que ya va en los precios de su lista.</summary>
    public string TextoAjusteCliente => Cliente is null || (Cliente.Descuento == 0 && Cliente.Recargo == 0) ? ""
        : (Cliente.Descuento != 0 ? $"− {Cliente.Descuento:0.##} %" : "") + (Cliente.Recargo != 0 ? $" + {Cliente.Recargo:0.##} %" : "");

    /// <summary>Dirección, localidad y provincia, para controlar que sea el cliente correcto.</summary>
    public string TextoDireccion => Cliente is null ? ""
        : string.Join(", ", new[] { Cliente.Direccion, Cliente.Localidad, Cliente.Provincia }.Where(t => !string.IsNullOrWhiteSpace(t)));

    public string TextoTelefono => string.IsNullOrWhiteSpace(Cliente?.Telefono) ? "—" : Cliente.Telefono;

    public string TextoCuit => string.IsNullOrWhiteSpace(Cliente?.Cuit) ? "—" : Cliente.Cuit;

    public string? ObservacionesCliente => Cliente?.Observaciones;

    /// <summary>"Disp. a cta.": lo que le queda del límite de crédito, descontando también los pedidos sin facturar.</summary>
    [ObservableProperty]
    private string textoDisponible = "";

    /// <summary>Lo que el cliente todavía debe en cuenta corriente.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MuestraSaldo))]
    private string textoSaldo = "";

    public bool MuestraSaldo => TextoSaldo.Length > 0;

    // ---------- Comprobante (contado o cuenta corriente), vendedor y lista ----------

    public IReadOnlyList<OpcionCondicion> Condiciones { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EsCuentaCorriente))]
    [NotifyPropertyChangedFor(nameof(PuedeValidarCuenta))]
    private OpcionCondicion? condicionElegida;

    public bool EsCuentaCorriente => CondicionElegida?.Valor == CondicionVenta.CuentaCorriente;

    /// <summary>El combo se bloquea para el consumidor final y los clientes sin cuenta corriente.</summary>
    public bool PuedeCuentaCorriente => !SinCobro && Cliente is { CuentaCorriente: true } c
        && (c.CuentaBloqueada is null || Tipo != TipoComprobante.Factura)
        && c.CondicionIva != nameof(CondicionIva.ConsumidorFinal);

    /// <summary>"Valida cuenta corriente": sin la tilde, este comprobante se hace aunque el cliente supere su límite.</summary>
    [ObservableProperty]
    private bool validaCuentaCorriente = true;

    /// <summary>Por qué este cliente va solo de contado aunque tenga cuenta corriente (deshabilitada o con deuda muy vencida).</summary>
    public string? AvisoCuenta => EsNotaCredito || Tipo == TipoComprobante.NotaDebito ? null : Cliente?.CuentaBloqueada;

    /// <summary>"Fijo" en la ficha del cliente: en la factura no se cambia.</summary>
    public bool PuedeCambiarLista => Cliente is not { ListaFija: true };

    public bool PuedeCambiarVendedor => Cliente is not { VendedorFijo: true, Vendedor: not null };

    public bool PuedeCambiarTransporte => Cliente is not { TransporteFijo: true, Transporte: not null };

    public bool MuestraValidaCuenta => !EsNotaCredito;

    /// <summary>De contado no hay nada que validar.</summary>
    public bool PuedeValidarCuenta => SinCobro || EsCuentaCorriente;

    public ObservableCollection<VendedorDto> Vendedores { get; } = [];

    [ObservableProperty]
    private VendedorDto? vendedorElegido;

    /// <summary>Código del vendedor (ej. 00002): Enter lo busca en el combo.</summary>
    [ObservableProperty]
    private string codigoVendedor = "";

    partial void OnVendedorElegidoChanged(VendedorDto? value) => CodigoVendedor = value?.Codigo ?? "";

    [ObservableProperty]
    private OpcionTexto listaElegida = ClientesViewModel.Listas[0];

    partial void OnListaElegidaChanged(OpcionTexto value)
    {
        if (!cargandoCliente && Cliente is not null)
        {
            _ = ActualizarPreciosAsync();
        }
    }

    /// <summary>La lista va a la API solo si no es la del cliente.</summary>
    private string? ListaDistinta => Cliente is null || ListaElegida.Valor == Cliente.Lista ? null : ListaElegida.Valor;

    [ObservableProperty]
    private DateTime? vencimiento;

    [ObservableProperty]
    private string observaciones = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(LlevaBultos))]
    private bool generaRemito;

    [ObservableProperty]
    private int? bultos;

    // ---------- Moneda ----------

    public static IReadOnlyList<OpcionTexto> Monedas { get; } = [new(nameof(Moneda.Pesos), "Pesos"), new(nameof(Moneda.Dolares), "Dólares")];

    /// <summary>Pesos o dólares: los precios, el flete y los totales se ven en esa moneda; se graba siempre en pesos.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EsDolares), nameof(SimboloMoneda))]
    private OpcionTexto monedaElegida = Monedas[0];

    public bool EsDolares => MonedaElegida.Valor == nameof(Moneda.Dolares);

    public string SimboloMoneda => EsDolares ? "U$S" : "$";

    /// <summary>Cotización con la que se convirtieron los precios que se ven en dólares.</summary>
    private decimal? cotizacionAplicada;

    partial void OnMonedaElegidaChanged(OpcionTexto value)
    {
        if (EsDolares && Cotizacion is not > 0)
        {
            Error = "Cargá la cotización del dólar para facturar en dólares.";
            cotizacionAplicada = null;
            MonedaElegida = Monedas[0];
            return;
        }

        Convertir(EsDolares ? 1 / Cotizacion!.Value : cotizacionAplicada ?? 1);
        cotizacionAplicada = EsDolares ? Cotizacion : null;
    }

    partial void OnCotizacionChanged(decimal? value)
    {
        if (EsDolares && value is > 0 && cotizacionAplicada is { } anterior && anterior != value)
        {
            Convertir(anterior / value.Value);
            cotizacionAplicada = value;
        }

        Recalcular();
    }

    /// <summary>Pasa los precios y el flete de una moneda a la otra.</summary>
    private void Convertir(decimal factor)
    {
        foreach (var fila in Cargados)
        {
            fila.PrecioUnitario = fila.PrecioUnitario * factor;
        }

        Flete = Flete * factor;
        DescuentoImporte = DescuentoImporte * factor;
        foreach (var cuenta in OtrasCuentas)
        {
            cuenta.Importe = cuenta.Importe * factor;
        }

        Recalcular();
    }

    /// <summary>Un importe de pantalla en pesos.</summary>
    private decimal APesos(decimal importe) => EsDolares ? CalculadoraComprobante.Redondear(importe * (Cotizacion ?? 0)) : importe;

    // ---------- Renglones ----------

    public ObservableCollection<RenglonVenta> Renglones { get; } = [];

    /// <summary>El renglón donde está el foco: sus datos se ven en "Datos del artículo".</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DatosArticulo), nameof(PrecioActualizadoEl))]
    private RenglonVenta? renglonActual;

    /// <summary>La foto del artículo del renglón, si tiene.</summary>
    [ObservableProperty]
    private byte[]? fotoArticulo;

    /// <summary>De qué artículo es la foto que se ve (o se está trayendo).</summary>
    private Guid? articuloDeLaFoto;

    partial void OnRenglonActualChanged(RenglonVenta? value) => _ = TraerFotoAsync();

    /// <summary>Trae la foto del artículo que se está mirando. Si no se pudo, no se muestra: no frena la venta.</summary>
    public async Task TraerFotoAsync()
    {
        var articulo = DatosArticulo is { TieneFoto: true } a ? a.Id : (Guid?)null;
        if (articulo == articuloDeLaFoto)
        {
            return;
        }

        articuloDeLaFoto = articulo;
        FotoArticulo = null;
        if (articulo is { } id && (await api.FotoArticuloAsync(id)).Valor is { } foto && articuloDeLaFoto == id)
        {
            FotoArticulo = foto.Datos;
        }
    }

    public ArticuloVentaDto? DatosArticulo => RenglonActual?.Articulo;

    /// <summary>Cuándo cambió por última vez el costo, que es lo que mueve el precio.</summary>
    public string PrecioActualizadoEl => DatosArticulo?.CostoModificadoEn?.ToLocalTime().ToString("dd/MM/yyyy") ?? "—";

    public ObservableCollection<ArticuloVentaDto> ResultadosArticulos { get; } = [];

    [ObservableProperty]
    private ArticuloVentaDto? resultadoElegido;

    [ObservableProperty]
    private bool mostrarSeleccion;

    /// <summary>El renglón que abrió "Selección de artículos".</summary>
    private RenglonVenta? renglonEnBusqueda;

    private IEnumerable<RenglonVenta> Cargados => Renglones.Where(r => r.Cargado);

    // ---------- Totales ----------

    /// <summary>Descuento general: en % o en pesos (<see cref="DescuentoImporte"/>). Cargar uno vacía el otro.</summary>
    [ObservableProperty]
    private decimal? descuentoPorcentaje;

    /// <summary>En la moneda que se ve.</summary>
    [ObservableProperty]
    private decimal? descuentoImporte;

    /// <summary>El % que se está descontando, se haya cargado como se haya cargado.</summary>
    private decimal DescuentoGeneral => DescuentoImporte is > 0
        ? CalculadoraComprobante.PorcentajeDe(DescuentoImporte.Value, Subtotal)
        : DescuentoPorcentaje is >= 0 and <= 100 ? DescuentoPorcentaje.Value : 0;

    [ObservableProperty]
    private decimal? flete;

    [ObservableProperty]
    private decimal subtotal;

    [ObservableProperty]
    private decimal neto;

    [ObservableProperty]
    private decimal iva;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MuestraInternos))]
    private decimal impuestosInternos;

    /// <summary>Lo que se descuenta en pesos por el descuento general, como se ve en pantalla.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MuestraDescuento), nameof(TextoDescuento))]
    private decimal importeDescuento;

    public bool MuestraDescuento => ImporteDescuento != 0;

    public string TextoDescuento => $"Descuento {DescuentoGeneral:0.##} %";

    public bool MuestraInternos => ImpuestosInternos != 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MuestraExento))]
    private decimal exento;

    public bool MuestraExento => Exento != 0;

    [ObservableProperty]
    private decimal total;

    /// <summary>Factura A: IVA aparte. En B se muestra "IVA incluido"; en el presupuesto no se muestra.</summary>
    public bool MuestraIva => !EsNegro;

    public string TextoIva => PreciosConIva ? "IVA incluido" : "IVA";

    public decimal TotalCantidad => Cargados.Sum(r => r.Cantidad ?? 0);

    // ---------- Cobro (Movimientos de caja) ----------

    [ObservableProperty]
    private bool mostrarCobro;

    /// <summary>Con qué se cobra: "Movimientos de caja".</summary>
    public MediosPagoViewModel Medios { get; } = new();

    /// <summary>Del dólar: para mostrar el comprobante en dólares y para cobrar en esa moneda.</summary>
    [ObservableProperty]
    private decimal? cotizacion;

    /// <summary>En dólares: lo que da el comprobante en pesos, que es lo que se graba y se cobra.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TotalACobrar))]
    private decimal totalPesos;

    public decimal TotalACobrar => EsDolares ? TotalPesos : Total;

    // ---------- Estado ----------

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConfirmarCommand), nameof(CerrarComprobanteCommand))]
    private bool ocupado;

    [ObservableProperty]
    private string? error;

    [ObservableProperty]
    private string? mensaje;

    [ObservableProperty]
    private ComprobanteDto? ultimoComprobante;

    // ---------- Cliente ----------

    /// <summary>Enter en el código de cliente.</summary>
    [RelayCommand]
    public async Task BuscarClientePorCodigoAsync()
    {
        Error = null;
        var codigo = CodigoCliente.Trim();
        if (codigo.Length == 0)
        {
            Pedir("RazonSocial");
            return;
        }

        var resultado = await api.ObtenerClientePorCodigoAsync(codigo);
        if (!resultado.Correcto)
        {
            Error = resultado.Error;
            return;
        }

        if (resultado.Valor is null)
        {
            Error = $"No hay ningún cliente con el código {codigo}. Con Tab buscás por razón social.";
            return;
        }

        await UsarClienteAsync(resultado.Valor);
    }

    /// <summary>Enter en la razón social: si hay una sola coincidencia la toma; si hay varias, despliega la lista.</summary>
    [RelayCommand]
    public async Task BuscarClientePorRazonSocialAsync()
    {
        Error = null;
        var texto = RazonSocial.Trim();
        if (texto.Length < 2)
        {
            Error = "Escribí al menos 2 letras de la razón social.";
            return;
        }

        var resultado = await api.BuscarClientesVentaAsync(texto);
        if (!resultado.Correcto)
        {
            Error = resultado.Error;
            return;
        }

        var activos = resultado.Valor!.Items.Where(c => c.Activo).ToList();
        Coincidencias.Clear();
        foreach (var c in activos)
        {
            Coincidencias.Add(c);
        }

        switch (activos.Count)
        {
            case 0:
                Error = $"Ningún cliente activo coincide con \"{texto}\".";
                break;
            case 1:
                await ElegirClienteAsync(activos[0]);
                break;
            default:
                CoincidenciaElegida = activos[0];
                MostrarCoincidencias = true;
                Pedir("Coincidencias");
                break;
        }
    }

    /// <summary>Enter en la lista de coincidencias.</summary>
    [RelayCommand]
    public async Task ElegirClienteAsync(ClienteResumenDto? elegido)
    {
        elegido ??= CoincidenciaElegida;
        MostrarCoincidencias = false;
        if (elegido is null)
        {
            return;
        }

        var resultado = await api.ObtenerClienteVentaAsync(elegido.Id);
        if (!resultado.Correcto)
        {
            Error = resultado.Error;
            return;
        }

        await UsarClienteAsync(resultado.Valor!);
    }

    private async Task UsarClienteAsync(ClienteDto elegido)
    {
        if (!elegido.Activo)
        {
            Error = $"El cliente {elegido.Codigo} está dado de baja.";
            return;
        }

        if (!elegido.Facturable && (Tipo == TipoComprobante.Factura || SinCobro))
        {
            Error = $"{elegido.RazonSocial} está marcado como no facturable en su ficha.";
            return;
        }

        if (Tipo == TipoComprobante.NotaPedido && (!elegido.CuentaCorriente || elegido.CondicionIva == nameof(CondicionIva.ConsumidorFinal)))
        {
            Error = $"{elegido.RazonSocial} no tiene cuenta corriente: la nota de pedido se hace solo a clientes con cuenta.";
            return;
        }

        if (Cargados.Any() && Cliente is not null && Cliente.Id != elegido.Id)
        {
            Error = "Ya hay artículos cargados con los precios de otro cliente. Borrá los renglones para cambiarlo.";
            CodigoCliente = Cliente.Codigo;
            RazonSocial = Cliente.RazonSocial;
            return;
        }

        cargandoCliente = true;
        try
        {
            Cliente = elegido;
            CodigoCliente = elegido.Codigo;
            RazonSocial = elegido.RazonSocial;
            ListaElegida = Listas.FirstOrDefault(l => l.Valor == elegido.Lista) ?? Listas[0];
            // Arranca con la condición de su ficha: cuenta corriente, salvo que se le haya puesto contado.
            CondicionElegida = CondicionDe(PuedeCuentaCorriente && elegido.CondicionHabitual == nameof(CondicionVenta.CuentaCorriente)
                ? CondicionVenta.CuentaCorriente : CondicionVenta.Contado);
            if (EsNotaPedido)
            {
                Prioridad = elegido.PrioridadPedido;
            }

            if (elegido.Vendedor is { } v && Vendedores.FirstOrDefault(x => x.Usuario.Equals(v, StringComparison.OrdinalIgnoreCase)) is { } delCliente)
            {
                VendedorElegido = delCliente;
            }

            UsarTransporte(elegido.Transporte);
        }
        finally
        {
            cargandoCliente = false;
        }

        Recalcular();
        Pedir("Codigo", Renglones.FirstOrDefault(r => !r.Cargado));
        await Task.WhenAll(CalcularDisponibleAsync(), AvisarPendientesAsync());
    }

    private async Task CalcularDisponibleAsync()
    {
        TextoDisponible = "";
        TextoSaldo = "";
        if (Cliente is not { } c)
        {
            return;
        }

        if (!c.CuentaCorriente)
        {
            TextoDisponible = "Sin cuenta corriente";
            return;
        }

        var saldo = await api.SaldoCuentaCorrienteAsync(c.Id);
        if (saldo.Correcto)
        {
            TextoSaldo = saldo.Valor!.Saldo.ToString("C2");
        }

        TextoDisponible = c.LimiteCredito is not { } limite ? "Sin límite"
            : saldo.Correcto ? (limite - saldo.Valor!.Saldo - saldo.Valor.Cheques - saldo.Valor.SinFacturar).ToString("C2") : "";
    }

    // ---------- Vendedor ----------

    /// <summary>Enter en el código de vendedor.</summary>
    [RelayCommand]
    public void BuscarVendedor()
    {
        Error = null;
        var codigo = CodigoVendedor.Trim();
        if (codigo.Length == 0)
        {
            return;
        }

        var encontrado = Vendedores.FirstOrDefault(v => v.Codigo == codigo)
            ?? (int.TryParse(codigo, out var n) ? Vendedores.FirstOrDefault(v => int.TryParse(v.Codigo, out var m) && m == n) : null);
        if (encontrado is null)
        {
            Error = $"No hay ningún vendedor con el código {codigo}.";
            CodigoVendedor = VendedorElegido?.Codigo ?? "";
            return;
        }

        VendedorElegido = encontrado;
    }

    // ---------- Notas de pedido y remitos para facturar ----------

    /// <summary>La ventana "Pedidos pendientes de facturar".</summary>
    public PedidosPendientesViewModel Pendientes { get; } = new();

    [ObservableProperty]
    private bool mostrarPendientes;

    /// <summary>Ej. "Tiene 2 notas de pedido o remitos sin facturar."</summary>
    [ObservableProperty]
    private string? avisoPendientes;

    /// <summary>El botón Pedidos aparece solo si el cliente tiene notas de pedido sin facturar.</summary>
    [ObservableProperty]
    private bool hayPedidos;

    /// <summary>El botón Remitos aparece solo en blanco y si el cliente tiene remitos sin facturar.</summary>
    [ObservableProperty]
    private bool hayRemitos;

    private async Task AvisarPendientesAsync()
    {
        AvisoPendientes = null;
        HayPedidos = HayRemitos = false;
        if (!PuedeTraerPendientes || Cliente is null || Cliente.CondicionIva == nameof(CondicionIva.ConsumidorFinal))
        {
            return;
        }

        var resultado = await api.PendientesAsync(Cliente.Id);
        if (resultado.Correcto)
        {
            HayPedidos = resultado.Valor!.Any(p => p.Nombre == TipoComprobante.NotaPedido.Nombre(Circuito.Blanco));
            HayRemitos = !EsNegro && resultado.Valor!.Any(p => p.Nombre == TipoComprobante.Remito.Nombre(Circuito.Blanco));
        }

        if (resultado.Correcto && resultado.Valor!.Count > 0)
        {
            AvisoPendientes = resultado.Valor.Count == 1
                ? $"Tiene {resultado.Valor[0].Nombre.ToLowerInvariant()} sin facturar (botones Pedidos y Remitos, o F7)."
                : $"Tiene {resultado.Valor.Count} notas de pedido o remitos sin facturar (botones Pedidos y Remitos, o F7).";
        }
    }

    /// <summary>Botones Pedidos y Remitos (o F7, los dos): lista lo que el cliente tiene sin facturar.</summary>
    /// <param name="tipo">"NotaPedido", "Remito" o null para los dos.</param>
    [RelayCommand]
    public async Task TraerPendientesAsync(string? tipo)
    {
        Error = null;
        if (!PuedeTraerPendientes || !ControlarCliente())
        {
            return;
        }

        var resultado = await api.PendientesAsync(Cliente!.Id);
        if (!resultado.Correcto)
        {
            Error = resultado.Error;
            return;
        }

        // Lo que ya está en la factura no se ofrece de nuevo.
        var cargados = Renglones.Where(r => r.ItemOrigenId is not null).Select(r => r.ItemOrigenId!.Value).ToHashSet();
        var pedidos = resultado.Valor!
            .Where(p => tipo is null || p.EsRemito == (tipo == nameof(TipoComprobante.Remito)))
            .Select(p => p with { Items = p.Items.Where(i => !cargados.Contains(i.ItemId)).ToList() })
            .Where(p => p.Items.Count > 0).ToList();
        if (pedidos.Count == 0)
        {
            Error = cargados.Count > 0 ? "Lo pendiente del cliente ya está cargado en la factura."
                : tipo switch
                {
                    nameof(TipoComprobante.NotaPedido) => "El cliente no tiene notas de pedido sin facturar.",
                    nameof(TipoComprobante.Remito) => "El cliente no tiene remitos sin facturar.",
                    _ => "El cliente no tiene notas de pedido ni remitos sin facturar.",
                };
            return;
        }

        Pendientes.Cargar(tipo switch
        {
            nameof(TipoComprobante.NotaPedido) => "Pedidos pendientes de facturar",
            nameof(TipoComprobante.Remito) => "Remitos pendientes de facturar",
            _ => "Pedidos y remitos pendientes de facturar",
        }, Cliente.RazonSocial, pedidos, a => PreciosConIva ? a.PrecioConIva : a.PrecioNeto);
        MostrarPendientes = true;
        Pedir("Pendientes");
    }

    private void CancelarPendientes()
    {
        MostrarPendientes = false;
        Pedir("Codigo", Renglones.Last());
    }

    /// <summary>Aceptar en "Pedidos pendientes de facturar": carga en la factura lo elegido.</summary>
    private void TraerElegidos()
    {
        var elegidas = Pendientes.Elegidas;
        var descuento = elegidas[0].Pedido.DescuentoPorcentaje; // el mismo en todas
        if (descuento != 0 && Cargados.Any() && descuento != (DescuentoPorcentaje ?? 0))
        {
            Pendientes.Error = $"El pedido tiene {descuento:0.##} % de descuento general y la factura ya empezada, otro: facturalo por separado.";
            return;
        }

        MostrarPendientes = false;

        // El descuento general viene con el pedido. En pesos llega como %, así se reparte si se factura en partes.
        if (descuento != 0 && DescuentoPorcentaje is null or 0 && DescuentoImporte is null or 0)
        {
            DescuentoPorcentaje = descuento;
        }

        // Si el pedido se autorizó pasado del límite, la factura no se frena por lo mismo.
        ValidaCuentaCorriente &= elegidas.All(l => l.Pedido.ValidaCuentaCorriente);
        UsarTransporte(elegidas.Select(l => l.Pedido.Transporte).FirstOrDefault(t => t is not null));

        var factor = EsDolares && Cotizacion is > 0 ? 1 / Cotizacion.Value : 1;
        var vacio = Renglones.IndexOf(Renglones.First(r => !r.Cargado));
        foreach (var linea in elegidas)
        {
            var item = linea.Item!;
            Renglones.Insert(vacio++, new RenglonVenta
            {
                Articulo = item.Articulo,
                Codigo = item.Articulo.Codigo,
                Descripcion = item.Articulo.Descripcion,
                Cantidad = linea.Cantidad,
                Bonificacion = item.Bonificacion == 0 ? null : item.Bonificacion,
                PrecioUnitario = item.PrecioUnitario * factor,
                ItemOrigenId = item.ItemId,
                Origen = $"{linea.Pedido.Nombre} {linea.Pedido.NumeroCompleto}",
            });
        }

        AvisoPendientes = null;
        Pedir("Codigo", Renglones.Last());
    }

    private OpcionCondicion? CondicionDe(CondicionVenta valor) => Condiciones.FirstOrDefault(c => c.Valor == valor);

    private void UsarTransporte(string? transporte)
    {
        if (transporte is null)
        {
            return;
        }

        if (!Transportes.Contains(transporte))
        {
            Transportes.Add(transporte); // se dio de baja, pero el cliente o el pedido lo siguen teniendo
        }

        TransporteElegido = transporte;
    }

    // ---------- Grilla ----------

    /// <summary>
    /// Enter en la celda donde se busca: código propio, código de origen o palabras de la descripción. Si coincide uno solo
    /// se carga; si no, abre "Selección de artículos". Con el renglón vacío y artículos cargados, pasa a confirmar.
    /// </summary>
    public async Task BuscarArticuloAsync(RenglonVenta fila)
    {
        Error = null;
        if (!ControlarCliente())
        {
            return;
        }

        var texto = fila.Codigo.Trim();
        if (texto.Length == 0)
        {
            if (fila.EsConcepto)
            {
                Pedir("Precio", fila);
            }
            else if (fila.Articulo is { } cargado)
            {
                fila.Codigo = cargado.Codigo;
                Pedir("Cantidad", fila);
            }
            else if (Cargados.Any())
            {
                await ConfirmarAsync();
            }

            return;
        }

        if (fila.Articulo?.Codigo == texto)
        {
            Pedir("Cantidad", fila);
            return;
        }

        var resultado = await api.BuscarArticulosVentaAsync(texto, Cliente!.Id, ListaDistinta);
        if (!resultado.Correcto)
        {
            Error = resultado.Error;
            return;
        }

        var encontrados = resultado.Valor!;
        if (AdmiteConceptos && !encontrados.PorCodigo)
        {
            UsarConcepto(fila, texto);
            return;
        }

        switch (encontrados.Articulos.Count)
        {
            case 0:
                Error = BuscadorArticuloViewModel.SinResultados(texto);
                break;
            case 1:
                UsarArticulo(fila, encontrados.Articulos[0]);
                break;
            default:
                ResultadosArticulos.Clear();
                foreach (var a in encontrados.Articulos)
                {
                    ResultadosArticulos.Add(a);
                }

                renglonEnBusqueda = fila;
                ResultadoElegido = ResultadosArticulos[0];
                MostrarSeleccion = true;
                Pedir("Seleccion");
                break;
        }
    }

    /// <summary>Enter (o doble clic) en la selección de artículos.</summary>
    [RelayCommand]
    public void ElegirArticulo(ArticuloVentaDto? elegido)
    {
        elegido ??= ResultadoElegido;
        MostrarSeleccion = false;
        var fila = renglonEnBusqueda ?? Renglones.Last();
        renglonEnBusqueda = null;
        if (elegido is not null)
        {
            UsarArticulo(fila, elegido);
        }
        else
        {
            Pedir("Codigo", fila);
        }
    }

    [RelayCommand]
    public void CancelarSeleccion()
    {
        MostrarSeleccion = false;
        MostrarCoincidencias = false;
        if (Cliente is null)
        {
            Pedir("RazonSocial");
        }
        else
        {
            var fila = renglonEnBusqueda ?? Renglones.Last();
            fila.Codigo = fila.Articulo?.Codigo ?? fila.Codigo; // no se cambió: vuelve el código que tenía
            Pedir("Codigo", fila);
        }

        renglonEnBusqueda = null;
    }

    /// <summary>La nota de débito cobra conceptos (intereses, gastos): si lo escrito no es un código, va como está.</summary>
    public bool AdmiteConceptos => Tipo == TipoComprobante.NotaDebito;

    public string AyudaBusqueda => AdmiteConceptos ? "Código, código de origen o el concepto (ej. Intereses por mora), y Enter" : BuscadorArticuloViewModel.Ayuda;

    private void UsarConcepto(RenglonVenta fila, string concepto)
    {
        if (!fila.EsConcepto)
        {
            var eraNuevo = !fila.Cargado;
            fila.EsConcepto = true;
            fila.Articulo = null;
            fila.Cantidad = 1;
            fila.PrecioUnitario = fila.Bonificacion = null;
            if (eraNuevo && fila == Renglones.Last())
            {
                Renglones.Add(new RenglonVenta());
            }
        }

        fila.Codigo = "";
        fila.Descripcion = concepto;
        RenglonActual = fila;
        Pedir("Precio", fila);
    }

    /// <summary>Enter en el concepto ya cargado, que se puede corregir.</summary>
    public void ConfirmarConcepto(RenglonVenta fila)
    {
        if (fila.EsConcepto)
        {
            Pedir("Precio", fila);
        }
    }

    // ---------- Comprobante original (nota de crédito y nota de débito) ----------

    /// <summary>La factura que se corrige. Sus datos viajan con la nota.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoOriginal))]
    private ComprobanteDto? original;

    public string? TextoOriginal => Original is not { } o ? null : $"Corrige {o.Nombre.ToLowerInvariant()} {o.NumeroCompleto} del {o.Fecha:dd/MM/yyyy}";

    public bool LlevaOriginal => Tipo is TipoComprobante.NotaCredito or TipoComprobante.NotaDebito;

    public ObservableCollection<ComprobanteResumenDto> Facturas { get; } = [];

    [ObservableProperty]
    private ComprobanteResumenDto? facturaElegida;

    [ObservableProperty]
    private bool mostrarFacturas;

    /// <summary>Botón "Traer factura" (o F7): lista las facturas del cliente para elegir la que se corrige.</summary>
    [RelayCommand]
    public async Task BuscarFacturasAsync()
    {
        Error = null;
        if (!LlevaOriginal || !ControlarCliente())
        {
            return;
        }

        var resultado = await api.BuscarComprobantesAsync(new FiltroComprobantesDto(ClienteId: Cliente!.Id, Tipo: nameof(TipoComprobante.Factura), TamanoPagina: 100));
        if (!resultado.Correcto)
        {
            Error = resultado.Error;
            return;
        }

        Facturas.Clear();
        foreach (var f in resultado.Valor!.Items)
        {
            Facturas.Add(f);
        }

        if (Facturas.Count == 0)
        {
            Error = "El cliente no tiene facturas.";
            return;
        }

        FacturaElegida = Facturas[0];
        MostrarFacturas = true;
        Pedir("Facturas");
    }

    [RelayCommand]
    public async Task ElegirFacturaAsync()
    {
        MostrarFacturas = false;
        if (FacturaElegida is null)
        {
            return;
        }

        var resultado = await api.ObtenerComprobanteAsync(FacturaElegida.Id);
        if (!resultado.Correcto)
        {
            Error = resultado.Error;
            return;
        }

        await TraerOriginalAsync(resultado.Valor!);
    }

    /// <summary>
    /// Asocia la factura. En la nota de crédito trae además sus artículos en negativo, con el precio y la bonificación
    /// con que se vendieron: si la devolución es parcial, se corrige la cantidad o se quita el renglón.
    /// </summary>
    public async Task TraerOriginalAsync(ComprobanteDto factura)
    {
        if (Cliente?.Id != factura.ClienteId)
        {
            Limpiar(mantenerMensaje: false);
            var cliente = await api.ObtenerClienteVentaAsync(factura.ClienteId);
            if (!cliente.Correcto)
            {
                Error = cliente.Error;
                return;
            }

            await UsarClienteAsync(cliente.Valor!);
            if (Cliente is null)
            {
                return;
            }
        }

        Original = factura;
        VendedorElegido = Vendedores.FirstOrDefault(v => v.Usuario == factura.Vendedor) ?? VendedorElegido;
        CondicionElegida = CondicionDe(factura.CondicionVenta == nameof(CondicionVenta.CuentaCorriente) && PuedeCuentaCorriente
            ? CondicionVenta.CuentaCorriente : CondicionVenta.Contado);

        if (!EsNotaCredito)
        {
            Pedir("Codigo", Renglones.Last());
            return;
        }

        foreach (var vieja in Cargados.ToList())
        {
            Renglones.Remove(vieja);
        }

        DescuentoPorcentaje = factura.DescuentoPorcentaje == 0 ? null : factura.DescuentoPorcentaje;
        var faltan = new List<string>();
        foreach (var item in factura.Items)
        {
            var articulo = item.Codigo is null ? null : (await api.ArticuloVentaPorCodigoAsync(item.Codigo, factura.ClienteId)).Valor;
            if (articulo is null)
            {
                faltan.Add(item.Codigo ?? item.Descripcion);
                continue;
            }

            Renglones.Insert(Renglones.Count - 1, new RenglonVenta
            {
                Articulo = articulo with { ImpuestoInterno = item.ImpuestoInterno, AlicuotaIva = item.AlicuotaIva },
                Codigo = articulo.Codigo,
                Descripcion = item.Descripcion,
                Cantidad = -item.Cantidad,
                Bonificacion = item.Bonificacion == 0 ? null : item.Bonificacion,
                PrecioUnitario = item.PrecioUnitario,
            });
        }

        if (faltan.Count > 0)
        {
            Error = $"No se pudieron traer (dados de baja): {string.Join(", ", faltan)}.";
        }

        Pedir("Cantidad", Renglones[0].Cargado ? Renglones[0] : null);
    }

    private void UsarArticulo(RenglonVenta fila, ArticuloVentaDto articulo)
    {
        fila.EsConcepto = false;
        var eraNuevo = !fila.Cargado;
        // Al cambiar el artículo se propone el descuento del nuevo, salvo que el del anterior se haya tocado a mano.
        var sinTocar = (fila.Bonificacion ?? 0) == (fila.Articulo?.Bonificacion ?? 0);
        fila.Articulo = articulo;
        fila.Codigo = articulo.Codigo;
        fila.Descripcion = articulo.Descripcion;
        fila.PrecioUnitario = PrecioDeLista(articulo);
        if (eraNuevo || fila.Cantidad is null)
        {
            fila.Cantidad = EsNotaCredito ? -1 : 1;
            sinTocar = true;
        }

        if (sinTocar)
        {
            fila.Bonificacion = articulo.Bonificacion == 0 ? null : articulo.Bonificacion;
        }

        if (eraNuevo && fila == Renglones.Last())
        {
            Renglones.Add(new RenglonVenta());
        }

        RenglonActual = fila;
        OnPropertyChanged(nameof(DatosArticulo));
        _ = TraerFotoAsync();
        OnPropertyChanged(nameof(PrecioActualizadoEl));
        Pedir("Cantidad", fila);
    }

    /// <summary>Enter en la bonificación o en el precio: controla el renglón y pasa al código del renglón vacío.</summary>
    public void ConfirmarFila(RenglonVenta fila)
    {
        Error = null;
        if (!fila.Cargado)
        {
            Pedir("Codigo", fila);
            return;
        }

        if (ErrorDeFila(fila) is { } problema)
        {
            Error = problema.Texto;
            Pedir(problema.Campo, fila);
            return;
        }

        Pedir("Codigo", Renglones.Last());
    }

    /// <summary>Ctrl+Supr en el renglón o el botón ✕: lo quita (el renglón vacío del final queda).</summary>
    [RelayCommand]
    public void QuitarFila(RenglonVenta? fila)
    {
        fila ??= RenglonActual;
        if (fila is null || !fila.Cargado)
        {
            return;
        }

        var indice = Renglones.IndexOf(fila);
        Renglones.Remove(fila);
        RenglonActual = null;
        Pedir("Codigo", Renglones[Math.Min(indice, Renglones.Count - 1)]);
    }

    private (string Texto, string Campo)? ErrorDeFila(RenglonVenta fila)
    {
        if (fila.Articulo is { } cargado && fila.Codigo.Trim() != cargado.Codigo)
        {
            return ($"{cargado.Codigo}: escribiste \"{fila.Codigo.Trim()}\" para cambiar el artículo y falta el Enter.", "Codigo");
        }

        if (fila.EsConcepto && fila.Descripcion.Trim().Length == 0)
        {
            return ("Falta escribir el concepto.", "Descripcion");
        }

        var cant = fila.Cantidad ?? 0;
        if (EsNotaCredito && cant > 0)
        {
            fila.Cantidad = cant = -cant; // en la nota de crédito las cantidades van en negativo
        }

        if (cant == 0 || (!EsNotaCredito && cant < 0))
        {
            return ($"{fila.Nombre}: " + (EsNotaCredito ? "cargá la cantidad que se devuelve." : "la cantidad tiene que ser mayor a cero."), "Cantidad");
        }

        var bonif = fila.Bonificacion ?? 0;
        if (bonif is < 0 or > 100)
        {
            return ($"{fila.Nombre}: la bonificación tiene que estar entre 0 % y 100 %.", "Bonificacion");
        }

        if (fila.PrecioUnitario is null or < 0 || (fila.EsConcepto && fila.PrecioUnitario == 0))
        {
            return ($"{fila.Nombre}: falta el precio.", "Precio");
        }

        if (!EsNotaCredito && fila.Articulo is { } articulo && Tope(articulo, fila.PrecioUnitario.Value, bonif) is { } aviso)
        {
            return (aviso, "Bonificacion");
        }

        return null;
    }

    /// <summary>Al cambiar la lista: vuelve a pedir el precio de los renglones (los traídos de un pedido o remito quedan).</summary>
    private async Task ActualizarPreciosAsync()
    {
        foreach (var fila in Cargados.Where(r => !r.TieneOrigen && r.Articulo is not null).ToList())
        {
            var resultado = await api.ArticuloVentaPorCodigoAsync(fila.Articulo!.Codigo, Cliente!.Id, ListaDistinta);
            if (resultado is { Correcto: true, Valor: { } articulo })
            {
                fila.Articulo = articulo;
                fila.PrecioUnitario = PrecioDeLista(articulo);
            }
        }

        OnPropertyChanged(nameof(DatosArticulo));
        _ = TraerFotoAsync();
        OnPropertyChanged(nameof(PrecioActualizadoEl));
    }

    // ---------- Confirmar y cobrar ----------

    private bool PuedeConfirmar() => !Ocupado && Cliente is not null;

    /// <summary>Botón Confirmar (abajo) o F12: en contado abre el cobro; en cuenta corriente graba directo.</summary>
    [RelayCommand(CanExecute = nameof(PuedeConfirmar))]
    public async Task ConfirmarAsync()
    {
        if (MostrarPendientes)
        {
            Pendientes.Aceptar();
            return;
        }

        Error = null;
        if (!Cargados.Any())
        {
            Error = "Cargá al menos un artículo.";
            Pedir("Codigo", Renglones.Last());
            return;
        }

        foreach (var fila in Cargados)
        {
            if (ErrorDeFila(fila) is { } problema)
            {
                Error = problema.Texto;
                Pedir(problema.Campo, fila);
                return;
            }
        }

        if (DescuentoPorcentaje is < 0 or > 100)
        {
            Error = "El descuento tiene que estar entre 0 % y 100 %.";
            return;
        }

        if (DescuentoImporte is < 0 || DescuentoImporte > Math.Abs(Subtotal))
        {
            Error = $"El descuento no puede superar el subtotal ({SimboloMoneda} {Math.Abs(Subtotal):N2}).";
            return;
        }

        if (Flete is < 0)
        {
            Error = "El flete no puede ser negativo.";
            return;
        }

        if (Vencimiento is { } v && v.Date < FechaComprobante)
        {
            Error = "El vencimiento no puede ser anterior a la fecha.";
            return;
        }

        if (FechaEntrega is { } entrega && entrega.Date < FechaComprobante)
        {
            Error = "La fecha de entrega no puede ser anterior a la fecha.";
            return;
        }

        if (OtrasCuentas.FirstOrDefault(o => o.Importe is not (null or 0) && string.IsNullOrWhiteSpace(o.Cuenta)) is not null)
        {
            Error = "En otras cuentas falta elegir la cuenta.";
            return;
        }

        if (EsCuentaCorriente && !PuedeCuentaCorriente)
        {
            CondicionElegida = Condiciones.FirstOrDefault();
        }

        if (SinCobro || EsCuentaCorriente)
        {
            await CerrarComprobanteAsync();
            return;
        }

        await CargarCotizacionAsync();
        if (Medios.Total != TotalACobrar || Medios.Cargado == 0)
        {
            Medios.Reiniciar(TotalACobrar, Cotizacion);
        }

        MostrarCobro = true;
        Pedir("Cobro");
    }

    [RelayCommand]
    public void CancelarCobro()
    {
        MostrarCobro = false;
        Pedir("Codigo", Renglones.Last());
    }

    private bool PuedeCerrar() => !Ocupado;

    /// <summary>"Cerrar factura": graba el comprobante con su cobro.</summary>
    [RelayCommand(CanExecute = nameof(PuedeCerrar))]
    public async Task CerrarComprobanteAsync()
    {
        Error = null;
        if (Cliente is null || !Cargados.Any())
        {
            return;
        }

        var conCobro = !SinCobro && !EsCuentaCorriente;
        if (conCobro && Math.Abs(Medios.Diferencia) > 0.009m)
        {
            Error = $"Falta asignar {Medios.Diferencia:C2}. Enter en un monto vacío carga lo que falta.";
            return;
        }

        var pedido = new NuevoComprobanteDto(
            Tipo.ToString(),
            Cliente.Id,
            Cargados.Select(r => new NuevoItemDto(r.Articulo?.Id, r.Cantidad ?? 0, APesos(r.PrecioUnitario ?? 0), r.Bonificacion ?? 0,
                r.EsConcepto ? r.Descripcion.Trim() : null, r.ItemOrigenId)).ToList(),
            conCobro ? Medios.Pagos() : [],
            DescuentoPorcentaje ?? 0,
            Vendedor: VendedorElegido?.Usuario ?? Usuario,
            Observaciones: string.IsNullOrWhiteSpace(Observaciones) ? null : Observaciones.Trim(),
            CondicionVenta: (EsCuentaCorriente ? CondicionVenta.CuentaCorriente : CondicionVenta.Contado).ToString(),
            Lista: ListaDistinta,
            Flete: APesos(Flete ?? 0),
            FechaVencimiento: Vencimiento is { } v ? DateOnly.FromDateTime(v) : null,
            GeneraRemito: PuedeGenerarRemito && GeneraRemito,
            Bultos: LlevaBultos ? Bultos : null,
            Moneda: MonedaElegida.Valor,
            Cotizacion: EsDolares ? Cotizacion : null,
            ClaseComprobante: ClaseElegida,
            CuentaContable: CuentaElegida,
            Transporte: TransporteElegido,
            OtrasCuentas: OtrasCuentas.Where(o => o.Importe is not (null or 0)).Select(o => new OtraCuentaDto(o.Cuenta.Trim(), APesos(o.Importe!.Value))).ToList(),
            CamposDinamicos: CamposDinamicos.Where(c => !string.IsNullOrWhiteSpace(c.Valor)).Select(c => new CampoDinamicoDto(c.Nombre, c.Valor.Trim())).ToList(),
            FechaEntrega: EsNotaPedido && FechaEntrega is { } fe ? DateOnly.FromDateTime(fe) : null,
            Prioridad: EsNotaPedido ? Prioridad : null,
            ComprobanteAsociadoId: Original?.Id,
            DescuentoImporte: APesos(DescuentoImporte ?? 0),
            ValidaCuentaCorriente: ValidaCuentaCorriente);

        Ocupado = true;
        try
        {
            var resultado = await api.ConfirmarComprobanteAsync(pedido);
            if (!resultado.Correcto)
            {
                Error = resultado.Error;
                return;
            }

            UltimoComprobante = resultado.Valor;
            Mensaje = $"{resultado.Valor!.Nombre} {resultado.Valor.NumeroCompleto} grabado. Total {resultado.Valor.Total:C2}."
                + (resultado.Valor.RemitoId is not null ? " También se hizo el remito." : "");
            Limpiar(mantenerMensaje: true);
            PedirImpresion(ClaseImpreso.Venta, resultado.Valor.Id);
        }
        finally
        {
            Ocupado = false;
        }
    }

    /// <summary>Deja la pantalla lista para el comprobante siguiente.</summary>
    [RelayCommand]
    public void Nuevo() => Limpiar(mantenerMensaje: false);

    private void Limpiar(bool mantenerMensaje)
    {
        Renglones.Clear();
        Renglones.Add(new RenglonVenta());
        RenglonActual = null;
        cargandoCliente = true;
        Cliente = null;
        ListaElegida = Listas[0];
        cargandoCliente = false;
        CondicionElegida = Condiciones.FirstOrDefault();
        CodigoCliente = "";
        RazonSocial = "";
        TextoDisponible = "";
        TextoSaldo = "";
        HayPedidos = HayRemitos = false;
        MonedaElegida = Monedas[0];
        DescuentoPorcentaje = null;
        DescuentoImporte = null;
        Flete = null;
        Vencimiento = null;
        Original = null;
        MostrarFacturas = false;
        FechaEntrega = null;
        Prioridad = null;
        OtrasCuentas.Clear();
        foreach (var campo in CamposDinamicos)
        {
            campo.Valor = "";
        }

        ClaseElegida = clasePorDefecto;
        CuentaElegida = cuentaPorDefecto;
        TransporteElegido = transportePorDefecto;
        Observaciones = "";
        GeneraRemito = false;
        Bultos = null;
        ValidaCuentaCorriente = true;
        VendedorElegido = Vendedores.FirstOrDefault(v => v.Usuario.Equals(Usuario, StringComparison.OrdinalIgnoreCase));
        Medios.Reiniciar(0, null);
        cotizacionAplicada = null;
        MostrarCobro = false;
        MostrarPendientes = false;
        MostrarSeleccion = false;
        AvisoPendientes = null;
        Error = null;
        if (!mantenerMensaje)
        {
            Mensaje = null;
        }

        Recalcular();
        Pedir("Cliente");
    }

    // ---------- Cálculos ----------

    partial void OnDescuentoPorcentajeChanged(decimal? value)
    {
        if (value is not (null or 0))
        {
            DescuentoImporte = null;
        }

        Recalcular();
    }

    partial void OnDescuentoImporteChanged(decimal? value)
    {
        if (value is not (null or 0))
        {
            DescuentoPorcentaje = null;
        }

        Recalcular();
    }

    partial void OnFleteChanged(decimal? value) => Recalcular();

    private void AlCambiarRenglon(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(RenglonVenta.Total) or nameof(RenglonVenta.Articulo))
        {
            Recalcular();
        }
    }

    private void Recalcular()
    {
        var otras = TotalOtrasCuentas;
        var t = CalculadoraComprobante.Calcular(PreciosConIva,
            Cargados.Select(r => new RenglonACalcular(r.Cantidad ?? 0, r.PrecioUnitario ?? 0, r.Bonificacion ?? 0,
                r.Alicuota, r.Articulo?.ImpuestoInterno ?? 0)).ToList(),
            DescuentoPorcentaje is >= 0 and <= 100 ? DescuentoPorcentaje.Value : 0,
            (Flete is > 0 ? Flete.Value : 0) + otras, DescuentoImporte is > 0 ? DescuentoImporte.Value : 0);
        Subtotal = t.Subtotal;
        ImporteDescuento = t.Descuento;
        Neto = t.Neto;
        Exento = t.Exento;
        ImpuestosInternos = t.ImpuestosInternos;
        Iva = t.Iva21 + t.Iva105;
        Total = t.Total;
        TotalPesos = !EsDolares ? t.Total : CalculadoraComprobante.Calcular(PreciosConIva,
            Cargados.Select(r => new RenglonACalcular(r.Cantidad ?? 0, APesos(r.PrecioUnitario ?? 0), r.Bonificacion ?? 0,
                r.Alicuota, r.Articulo?.ImpuestoInterno ?? 0)).ToList(),
            DescuentoPorcentaje is >= 0 and <= 100 ? DescuentoPorcentaje.Value : 0,
            (Flete is > 0 ? APesos(Flete.Value) : 0) + OtrasCuentas.Sum(o => APesos(o.Importe ?? 0)),
            DescuentoImporte is > 0 ? APesos(DescuentoImporte.Value) : 0).Total;
        OnPropertyChanged(nameof(TextoDescuento));
        OnPropertyChanged(nameof(TotalOtrasCuentas));
        OnPropertyChanged(nameof(TotalCantidad));
    }

    /// <summary>Precio de lista en la moneda que se ve (en dólares, sin redondear, para que vuelva exacto a pesos).</summary>
    private decimal PrecioDeLista(ArticuloVentaDto a)
    {
        var pesos = PreciosConIva ? a.PrecioConIva : a.PrecioNeto;
        return EsDolares && Cotizacion is > 0 ? pesos / Cotizacion.Value : pesos;
    }

    /// <summary>Avisa si el descuento pasa el tope del artículo (la API lo vuelve a controlar).</summary>
    private string? Tope(ArticuloVentaDto a, decimal precio, decimal bonificacion)
    {
        if (a.DescuentoMaximo is not { } tope)
        {
            return null;
        }

        var efectivo = CalculadoraComprobante.DescuentoEfectivo(PrecioDeLista(a), precio, bonificacion, DescuentoGeneral);
        return efectivo > tope + 0.01m
            ? $"{a.Codigo}: el descuento queda en {efectivo:0.##} % y el máximo para esta lista es {tope:0.##} %."
            : null;
    }

    private bool ControlarCliente()
    {
        if (Cliente is not null)
        {
            return true;
        }

        Error = "Primero elegí el cliente.";
        Pedir("Cliente");
        return false;
    }

    private void Pedir(string campo, RenglonVenta? fila = null) => FocoPedido?.Invoke(campo, fila);
}
