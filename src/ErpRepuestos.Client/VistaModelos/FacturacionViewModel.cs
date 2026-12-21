using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Clientes;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Domain.Clientes;
using ErpRepuestos.Domain.Ventas;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Un renglón ya cargado en la grilla.</summary>
public sealed partial class RenglonVenta : ObservableObject
{
    public required ArticuloVentaDto Articulo { get; init; }

    /// <summary>Renglón de la nota de pedido o del remito que se está facturando.</summary>
    public long? ItemOrigenId { get; init; }

    /// <summary>Ej. "Nota de pedido NP 0001-00000012".</summary>
    public string? Origen { get; init; }

    public bool TieneOrigen => Origen is not null;

    public string Codigo => Articulo.Codigo;

    public string Descripcion => Articulo.Descripcion;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Total))]
    private decimal cantidad;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Total))]
    private decimal bonificacion;

    /// <summary>Precio que se ve (con IVA en factura B y presupuesto; sin IVA en factura A).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Total))]
    private decimal precioUnitario;

    public decimal Total => CalculadoraComprobante.Redondear(Cantidad * PrecioUnitario * (1 - Bonificacion / 100m));
}

/// <summary>
/// Factura, presupuesto o nota de crédito, con el recorrido del sistema anterior (F4):
/// código de cliente + Enter (o Tab a razón social y elegir de la lista), código de artículo + Enter
/// (o Tab a descripción, con % como comodín, y elegir con flechas + Enter), cantidad, % de bonificación y Enter
/// para el renglón siguiente. Confirmar abre el cobro (Movimientos de caja): en cada monto, Enter con el campo vacío
/// carga lo que falta, y Cerrar graba el comprobante.
/// </summary>
public sealed partial class FacturacionViewModel : PestanaViewModel
{
    /// <summary>Tarjetas y planes que se ofrecen al cobrar; se puede escribir otro.</summary>
    public static IReadOnlyList<string> PlanesTarjeta { get; } = ["Mercado Pago débito", "Mercado Pago crédito"];

    private readonly IApiVentas api;
    private readonly IApiArticulos? apiArticulos;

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
            foreach (RenglonVenta r in e.NewItems ?? Array.Empty<RenglonVenta>())
            {
                r.PropertyChanged += (_, _) => Recalcular();
            }

            Recalcular();
        };
    }

    public static string TituloPara(ModoTrabajo modo, TipoComprobante tipo) =>
        tipo.Nombre(modo == ModoTrabajo.Negro ? Circuito.Negro : Circuito.Blanco);

    /// <summary>Pide que la vista lleve el foco a un campo: "Cliente", "RazonSocial", "Codigo", "Cantidad", "Bonificacion", "Seleccion", "Cobro".</summary>
    public event Action<string>? FocoPedido;

    public ModoTrabajo Modo { get; }

    public TipoComprobante Tipo { get; }

    public string Usuario { get; }

    /// <summary>Presupuesto: fondo negro, como en el sistema anterior.</summary>
    public bool EsNegro => Modo == ModoTrabajo.Negro;

    public bool EsNotaCredito => Tipo == TipoComprobante.NotaCredito;

    /// <summary>Nota de pedido y remito: Confirmar graba directo, sin cobro.</summary>
    public bool SinCobro => Tipo.EsPendienteDeFacturar();

    /// <summary>Solo la factura (o el presupuesto) trae notas de pedido y remitos.</summary>
    public bool PuedeTraerPendientes => Tipo == TipoComprobante.Factura;

    public string Fecha { get; } = DateTime.Today.ToString("dd/MM/yyyy");

    // ---------- Cliente ----------

    [ObservableProperty]
    private string codigoCliente = "";

    [ObservableProperty]
    private string razonSocial = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Letra), nameof(PreciosConIva), nameof(TextoCliente), nameof(TextoLista), nameof(TextoCondicionIva),
        nameof(TextoIva), nameof(MuestraIva), nameof(TextoCuentaCorriente))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmarCommand))]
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

    public string TextoLista => Cliente is null ? "" : ClientesViewModel.NombreLista(Cliente.Lista) +
        (Cliente.Descuento != 0 ? $" − {Cliente.Descuento:0.##} %" : "") + (Cliente.Recargo != 0 ? $" + {Cliente.Recargo:0.##} %" : "");

    public string TextoCondicionIva => Cliente is null ? "" : ClientesViewModel.NombreCondicion(Cliente.CondicionIva);

    public string TextoCuentaCorriente => Cliente is null ? ""
        : !Cliente.CuentaCorriente ? "Sin cuenta corriente"
        : Cliente.LimiteCredito is { } l ? $"Cta. cte. · límite {l:C2}" : "Cta. cte. sin límite";

    // ---------- Renglón que se está cargando ----------

    [ObservableProperty]
    private string codigoArticulo = "";

    [ObservableProperty]
    private string descripcionArticulo = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DatosArticulo))]
    private ArticuloVentaDto? articuloEntrada;

    [ObservableProperty]
    private decimal? cantidad;

    [ObservableProperty]
    private decimal? bonificacion;

    [ObservableProperty]
    private decimal? precio;

    public ObservableCollection<ArticuloVentaDto> ResultadosArticulos { get; } = [];

    [ObservableProperty]
    private ArticuloVentaDto? resultadoElegido;

    [ObservableProperty]
    private bool mostrarSeleccion;

    public ObservableCollection<RenglonVenta> Renglones { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DatosArticulo))]
    private RenglonVenta? renglonSeleccionado;

    /// <summary>"Datos del artículo" (abajo a la izquierda): el que se está cargando o el renglón elegido.</summary>
    public ArticuloVentaDto? DatosArticulo => ArticuloEntrada ?? RenglonSeleccionado?.Articulo;

    // ---------- Totales ----------

    [ObservableProperty]
    private decimal? descuentoPorcentaje;

    [ObservableProperty]
    private decimal subtotal;

    [ObservableProperty]
    private decimal neto;

    [ObservableProperty]
    private decimal iva;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Diferencia))]
    private decimal total;

    /// <summary>Factura A: IVA aparte. En B se muestra "IVA incluido"; en el presupuesto no se muestra.</summary>
    public bool MuestraIva => !EsNegro;

    public string TextoIva => PreciosConIva ? "IVA incluido" : "IVA";

    public decimal TotalCantidad => Renglones.Sum(r => r.Cantidad);

    // ---------- Cobro (Movimientos de caja) ----------

    [ObservableProperty]
    private bool mostrarCobro;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Cargado), nameof(Diferencia))]
    private decimal? efectivo;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Cargado), nameof(Diferencia), nameof(DolaresEnPesos))]
    private decimal? dolares;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Cargado), nameof(Diferencia), nameof(DolaresEnPesos))]
    private decimal? cotizacion;

    [ObservableProperty]
    private string tarjetaPlan = "";

    [ObservableProperty]
    private int? tarjetaCuotas = 1;

    [ObservableProperty]
    private string tarjetaCupon = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Cargado), nameof(Diferencia))]
    private decimal? tarjetaMonto;

    [ObservableProperty]
    private string transferenciaCuenta = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Cargado), nameof(Diferencia))]
    private decimal? transferenciaMonto;

    [ObservableProperty]
    private string chequeBanco = "";

    [ObservableProperty]
    private string chequeNumero = "";

    [ObservableProperty]
    private DateTime? chequeFecha;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Cargado), nameof(Diferencia))]
    private decimal? chequeMonto;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Cargado), nameof(Diferencia))]
    private decimal? cuentaCorriente;

    public decimal DolaresEnPesos => CalculadoraComprobante.Redondear((Dolares ?? 0) * (Cotizacion ?? 0));

    public decimal Cargado => (Efectivo ?? 0) + DolaresEnPesos + (TarjetaMonto ?? 0) + (TransferenciaMonto ?? 0) + (ChequeMonto ?? 0) + (CuentaCorriente ?? 0);

    public decimal Diferencia => Total - Cargado;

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
            FocoPedido?.Invoke("RazonSocial");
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

        UsarCliente(resultado.Valor);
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
                FocoPedido?.Invoke("Coincidencias");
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

        UsarCliente(resultado.Valor!);
    }

    private void UsarCliente(ClienteDto elegido)
    {
        if (!elegido.Activo)
        {
            Error = $"El cliente {elegido.Codigo} está dado de baja.";
            return;
        }

        if (Renglones.Count > 0 && Cliente is not null && Cliente.Id != elegido.Id)
        {
            Error = "Ya hay artículos cargados con los precios de otro cliente. Borrá los renglones para cambiarlo.";
            return;
        }

        Cliente = elegido;
        CodigoCliente = elegido.Codigo;
        RazonSocial = elegido.RazonSocial;
        Recalcular();
        FocoPedido?.Invoke("Codigo");
        _ = AvisarPendientesAsync();
    }

    // ---------- Notas de pedido y remitos para facturar ----------

    public ObservableCollection<PendienteFacturarDto> Pendientes { get; } = [];

    [ObservableProperty]
    private PendienteFacturarDto? pendienteElegido;

    [ObservableProperty]
    private bool mostrarPendientes;

    /// <summary>Ej. "Tiene 2 notas de pedido o remitos sin facturar: F7 para traerlos."</summary>
    [ObservableProperty]
    private string? avisoPendientes;

    private async Task AvisarPendientesAsync()
    {
        AvisoPendientes = null;
        if (!PuedeTraerPendientes || Cliente is null)
        {
            return;
        }

        var resultado = await api.PendientesAsync(Cliente.Id);
        if (resultado.Correcto && resultado.Valor!.Count > 0)
        {
            AvisoPendientes = resultado.Valor.Count == 1
                ? $"Tiene {resultado.Valor[0].Nombre.ToLowerInvariant()} sin facturar: F7 para traerla."
                : $"Tiene {resultado.Valor.Count} notas de pedido o remitos sin facturar: F7 para traerlos.";
        }
    }

    /// <summary>F7: lista las notas de pedido y los remitos del cliente con algo sin facturar.</summary>
    [RelayCommand]
    public async Task TraerPendientesAsync()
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

        Pendientes.Clear();
        foreach (var p in resultado.Valor!)
        {
            Pendientes.Add(p);
        }

        if (Pendientes.Count == 0)
        {
            Error = "El cliente no tiene notas de pedido ni remitos sin facturar.";
            return;
        }

        PendienteElegido = Pendientes[0];
        MostrarPendientes = true;
        FocoPedido?.Invoke("Pendientes");
    }

    /// <summary>Enter en la lista: trae a la factura lo que falta facturar de ese comprobante.</summary>
    [RelayCommand]
    public void ElegirPendiente(PendienteFacturarDto? elegido)
    {
        elegido ??= PendienteElegido;
        MostrarPendientes = false;
        if (elegido is null)
        {
            return;
        }

        var origen = $"{elegido.Nombre} {elegido.NumeroCompleto}";
        foreach (var item in elegido.Items.Where(i => Renglones.All(r => r.ItemOrigenId != i.ItemId)))
        {
            Renglones.Add(new RenglonVenta
            {
                Articulo = item.Articulo,
                Cantidad = item.Pendiente,
                Bonificacion = item.Bonificacion,
                PrecioUnitario = item.PrecioUnitario,
                ItemOrigenId = item.ItemId,
                Origen = origen,
            });
        }

        AvisoPendientes = null;
        FocoPedido?.Invoke("Codigo");
    }

    // ---------- Artículos ----------

    /// <summary>Enter en el código de artículo.</summary>
    [RelayCommand]
    public async Task BuscarArticuloPorCodigoAsync()
    {
        Error = null;
        if (!ControlarCliente())
        {
            return;
        }

        var codigo = CodigoArticulo.Trim();
        if (codigo.Length == 0)
        {
            // Renglón vacío: Enter en el código con todo cargado pasa a confirmar.
            if (Renglones.Count > 0)
            {
                await ConfirmarAsync();
            }

            return;
        }

        var resultado = await api.ArticuloVentaPorCodigoAsync(codigo, Cliente!.Id);
        if (!resultado.Correcto)
        {
            Error = resultado.Error;
            return;
        }

        if (resultado.Valor is null)
        {
            Error = $"No hay ningún artículo activo con el código {codigo}. Con Tab buscás por descripción.";
            return;
        }

        UsarArticulo(resultado.Valor);
    }

    /// <summary>Enter en la descripción: abre "Selección de artículos". Busca por palabras sueltas, en cualquier orden (cam 250).</summary>
    [RelayCommand]
    public async Task BuscarArticuloPorDescripcionAsync()
    {
        Error = null;
        if (!ControlarCliente())
        {
            return;
        }

        var texto = DescripcionArticulo.Trim();
        if (texto.Length == 0)
        {
            return;
        }

        var resultado = await api.BuscarArticulosVentaAsync(texto, Cliente!.Id);
        if (!resultado.Correcto)
        {
            Error = resultado.Error;
            return;
        }

        ResultadosArticulos.Clear();
        foreach (var a in resultado.Valor!)
        {
            ResultadosArticulos.Add(a);
        }

        if (ResultadosArticulos.Count == 0)
        {
            Error = $"Ningún artículo coincide con \"{texto}\". Probá con menos palabras o más cortas (ej. cam 250).";
            return;
        }

        ResultadoElegido = ResultadosArticulos[0];
        MostrarSeleccion = true;
        FocoPedido?.Invoke("Seleccion");
    }

    /// <summary>Enter (o Aceptar) en la selección de artículos.</summary>
    [RelayCommand]
    public void ElegirArticulo(ArticuloVentaDto? elegido)
    {
        elegido ??= ResultadoElegido;
        MostrarSeleccion = false;
        if (elegido is not null)
        {
            UsarArticulo(elegido);
        }
        else
        {
            FocoPedido?.Invoke("Codigo");
        }
    }

    [RelayCommand]
    public void CancelarSeleccion()
    {
        MostrarSeleccion = false;
        MostrarCoincidencias = false;
        FocoPedido?.Invoke(Cliente is null ? "RazonSocial" : "Codigo");
    }

    private void UsarArticulo(ArticuloVentaDto articulo)
    {
        ArticuloEntrada = articulo;
        CodigoArticulo = articulo.Codigo;
        DescripcionArticulo = articulo.Descripcion;
        Cantidad = EsNotaCredito ? -1 : 1;
        Bonificacion = null;
        Precio = PrecioDeLista(articulo);
        FocoPedido?.Invoke("Cantidad");
    }

    /// <summary>Enter en la bonificación (o en el precio): agrega el renglón y vuelve al código.</summary>
    [RelayCommand]
    public void AgregarRenglon()
    {
        Error = null;
        if (ArticuloEntrada is not { } articulo)
        {
            FocoPedido?.Invoke("Codigo");
            return;
        }

        var cant = Cantidad ?? 0;
        if (EsNotaCredito && cant > 0)
        {
            cant = -cant; // en la nota de crédito las cantidades van en negativo
        }

        if (cant == 0 || (!EsNotaCredito && cant < 0))
        {
            Error = EsNotaCredito ? "Cargá la cantidad que se devuelve." : "La cantidad tiene que ser mayor a cero.";
            FocoPedido?.Invoke("Cantidad");
            return;
        }

        var bonif = Bonificacion ?? 0;
        if (bonif is < 0 or > 100)
        {
            Error = "La bonificación tiene que estar entre 0 % y 100 %.";
            FocoPedido?.Invoke("Bonificacion");
            return;
        }

        if (!EsNotaCredito && Tope(articulo, Precio ?? PrecioDeLista(articulo), bonif) is { } aviso)
        {
            Error = aviso;
            FocoPedido?.Invoke("Bonificacion");
            return;
        }

        Renglones.Add(new RenglonVenta
        {
            Articulo = articulo, Cantidad = cant, Bonificacion = bonif, PrecioUnitario = Precio ?? PrecioDeLista(articulo),
            ItemOrigenId = origenEnEdicion.Id, Origen = origenEnEdicion.Texto,
        });
        LimpiarEntrada();
        FocoPedido?.Invoke("Codigo");
    }

    /// <summary>Supr sobre un renglón.</summary>
    [RelayCommand]
    public void QuitarRenglon(RenglonVenta? renglon)
    {
        renglon ??= RenglonSeleccionado;
        if (renglon is not null)
        {
            Renglones.Remove(renglon);
        }
    }

    /// <summary>Doble clic o Enter en un renglón: vuelve a la línea de carga para corregirlo.</summary>
    [RelayCommand]
    public void EditarRenglon(RenglonVenta? renglon)
    {
        renglon ??= RenglonSeleccionado;
        if (renglon is null)
        {
            return;
        }

        Renglones.Remove(renglon);
        origenEnEdicion = (renglon.ItemOrigenId, renglon.Origen);
        ArticuloEntrada = renglon.Articulo;
        CodigoArticulo = renglon.Codigo;
        DescripcionArticulo = renglon.Descripcion;
        Cantidad = renglon.Cantidad;
        Bonificacion = renglon.Bonificacion == 0 ? null : renglon.Bonificacion;
        Precio = renglon.PrecioUnitario;
        FocoPedido?.Invoke("Cantidad");
    }

    // ---------- Confirmar y cobrar ----------

    private bool PuedeConfirmar() => !Ocupado && Cliente is not null;

    /// <summary>Botón Confirmar (abajo a la izquierda) o F12: abre el cobro.</summary>
    [RelayCommand(CanExecute = nameof(PuedeConfirmar))]
    public async Task ConfirmarAsync()
    {
        Error = null;
        if (ArticuloEntrada is not null)
        {
            AgregarRenglon();
            if (Error is not null)
            {
                return;
            }
        }

        if (Renglones.Count == 0)
        {
            Error = "Cargá al menos un artículo.";
            FocoPedido?.Invoke("Codigo");
            return;
        }

        if (DescuentoPorcentaje is < 0 or > 100)
        {
            Error = "El descuento tiene que estar entre 0 % y 100 %.";
            return;
        }

        if (await SinCobroAsync())
        {
            return;
        }

        if (Cotizacion is null && apiArticulos is not null)
        {
            var vigente = await apiArticulos.CotizacionVigenteAsync();
            Cotizacion = vigente.Valor?.Valor;
        }

        MostrarCobro = true;
        FocoPedido?.Invoke("Cobro");
    }

    private async Task<bool> SinCobroAsync()
    {
        if (!SinCobro)
        {
            return false;
        }

        await CerrarComprobanteAsync();
        return true;
    }

    /// <summary>Enter en un monto vacío: carga lo que falta para llegar al total ("doble Enter" del sistema anterior).</summary>
    [RelayCommand]
    public void Completar(string medio)
    {
        var falta = Diferencia;
        if (falta == 0)
        {
            return;
        }

        switch (medio)
        {
            case "Efectivo" when Efectivo is null or 0:
                Efectivo = falta;
                break;
            case "Dolares" when (Dolares is null or 0) && Cotizacion is > 0:
                Dolares = Math.Round(falta / Cotizacion.Value, 2, MidpointRounding.AwayFromZero);
                break;
            case "Tarjeta" when TarjetaMonto is null or 0:
                TarjetaMonto = falta;
                break;
            case "Transferencia" when TransferenciaMonto is null or 0:
                TransferenciaMonto = falta;
                break;
            case "Cheque" when ChequeMonto is null or 0:
                ChequeMonto = falta;
                break;
            case "CuentaCorriente" when CuentaCorriente is null or 0:
                CuentaCorriente = falta;
                break;
        }
    }

    [RelayCommand]
    public void CancelarCobro()
    {
        MostrarCobro = false;
        FocoPedido?.Invoke("Codigo");
    }

    private bool PuedeCerrar() => !Ocupado;

    /// <summary>"Cerrar factura": graba el comprobante con su cobro.</summary>
    [RelayCommand(CanExecute = nameof(PuedeCerrar))]
    public async Task CerrarComprobanteAsync()
    {
        Error = null;
        if (Cliente is null || Renglones.Count == 0)
        {
            return;
        }

        if (!SinCobro && Math.Abs(Diferencia) > 0.009m)
        {
            Error = $"Falta asignar {Diferencia:C2}. Enter en un monto vacío carga lo que falta.";
            return;
        }

        var pedido = new NuevoComprobanteDto(
            Tipo.ToString(),
            Cliente.Id,
            Renglones.Select(r => new NuevoItemDto(r.Articulo.Id, r.Cantidad, r.PrecioUnitario, r.Bonificacion, ItemOrigenId: r.ItemOrigenId)).ToList(),
            SinCobro ? [] : Pagos(),
            DescuentoPorcentaje ?? 0,
            Vendedor: Usuario);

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
            Mensaje = $"{resultado.Valor!.Nombre} {resultado.Valor.NumeroCompleto} grabado. Total {resultado.Valor.Total:C2}.";
            Limpiar(mantenerMensaje: true);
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
        LimpiarEntrada();
        Cliente = null;
        CodigoCliente = "";
        RazonSocial = "";
        DescuentoPorcentaje = null;
        Efectivo = Dolares = TarjetaMonto = TransferenciaMonto = ChequeMonto = CuentaCorriente = null;
        TarjetaPlan = TarjetaCupon = TransferenciaCuenta = ChequeBanco = ChequeNumero = "";
        TarjetaCuotas = 1;
        ChequeFecha = null;
        MostrarCobro = false;
        MostrarPendientes = false;
        AvisoPendientes = null;
        Error = null;
        if (!mantenerMensaje)
        {
            Mensaje = null;
        }

        Recalcular();
        FocoPedido?.Invoke("Cliente");
    }

    private List<NuevoPagoDto> Pagos()
    {
        var pagos = new List<NuevoPagoDto>();
        if (Efectivo is { } e and not 0)
        {
            pagos.Add(new("Efectivo", e));
        }

        if (Dolares is { } d and not 0)
        {
            pagos.Add(new("Dolares", DolaresEnPesos, MontoDolares: d, Cotizacion: Cotizacion));
        }

        if (TarjetaMonto is { } t and not 0)
        {
            pagos.Add(new("Tarjeta", t, TarjetaPlan, TarjetaCupon, TarjetaCuotas));
        }

        if (TransferenciaMonto is { } tr and not 0)
        {
            pagos.Add(new("Transferencia", tr, TransferenciaCuenta));
        }

        if (ChequeMonto is { } ch and not 0)
        {
            pagos.Add(new("Cheque", ch, ChequeBanco, ChequeNumero, Fecha: ChequeFecha is { } f ? DateOnly.FromDateTime(f) : null));
        }

        if (CuentaCorriente is { } cc and not 0)
        {
            pagos.Add(new("CuentaCorriente", cc));
        }

        return pagos;
    }

    // ---------- Cálculos ----------

    partial void OnDescuentoPorcentajeChanged(decimal? value) => Recalcular();

    private void Recalcular()
    {
        var t = CalculadoraComprobante.Calcular(PreciosConIva,
            Renglones.Select(r => new RenglonACalcular(r.Cantidad, r.PrecioUnitario, r.Bonificacion,
                Enum.Parse<AlicuotaIva>(r.Articulo.AlicuotaIva))).ToList(),
            DescuentoPorcentaje is >= 0 and <= 100 ? DescuentoPorcentaje.Value : 0);
        Subtotal = t.Subtotal;
        Neto = t.Neto + t.Exento;
        Iva = t.Iva21 + t.Iva105;
        Total = t.Total;
        OnPropertyChanged(nameof(TotalCantidad));
        OnPropertyChanged(nameof(Diferencia));
    }

    private decimal PrecioDeLista(ArticuloVentaDto a) => PreciosConIva ? a.PrecioConIva : a.PrecioNeto;

    /// <summary>Avisa antes de agregar el renglón si el descuento pasa el tope del artículo (la API lo vuelve a controlar).</summary>
    private string? Tope(ArticuloVentaDto a, decimal precio, decimal bonificacion)
    {
        if (a.DescuentoMaximo is not { } tope)
        {
            return null;
        }

        var efectivo = CalculadoraComprobante.DescuentoEfectivo(PrecioDeLista(a), precio, bonificacion, DescuentoPorcentaje ?? 0);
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
        FocoPedido?.Invoke("Cliente");
        return false;
    }

    /// <summary>Un renglón traído de una nota de pedido o un remito que volvió a la línea de carga para corregirlo.</summary>
    private (long? Id, string? Texto) origenEnEdicion;

    private void LimpiarEntrada()
    {
        origenEnEdicion = default;
        ArticuloEntrada = null;
        CodigoArticulo = "";
        DescripcionArticulo = "";
        Cantidad = null;
        Bonificacion = null;
        Precio = null;
    }
}
