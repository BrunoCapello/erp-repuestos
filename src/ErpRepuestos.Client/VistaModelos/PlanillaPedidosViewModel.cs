using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Ventas;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Una fila de la planilla: una nota de pedido con lo pedido, lo confirmado y lo facturado.</summary>
public sealed record FilaNotaPedido(NotaPedidoResumenDto Nota)
{
    public string Estado => Nota.Anulado ? "Anulado"
        : Nota.Facturado >= Nota.Pedido ? "Finalizado"
        : Nota.Confirmado == 0 ? "Sin empezar"
        : Nota.Confirmado < Nota.Pedido ? "En proceso"
        : "Preparado";

    // El color de la fila.
    public bool EsSinEmpezar => Estado == "Sin empezar";

    public bool EsEnProceso => Estado == "En proceso";

    public bool EsPreparado => Estado == "Preparado";

    public bool EsFinalizado => Estado == "Finalizado";

    /// <summary>Pasó la fecha de entrega prometida y todavía falta facturar algo.</summary>
    public bool Atrasado => !Nota.Anulado && Nota.Facturado < Nota.Pedido && Nota.FechaEntrega < DateOnly.FromDateTime(DateTime.Today);
}

/// <summary>Una línea del sumario al pie: cuántos pedidos hay en un estado y cuánto suman.</summary>
public sealed record LineaSumario(string Texto, int Cantidad, decimal Total);

/// <summary>Un renglón de la nota de pedido abierta en la planilla. El último, vacío, sirve para agregar un artículo.</summary>
public sealed partial class RenglonPlanilla : ObservableObject, IFilaCopiable
{
    public long? ItemId { get; init; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Cargado), nameof(AnchoBusqueda))]
    private Guid? articuloId;

    /// <summary>Lo que se escribe para buscar: código propio, código de origen o descripción. Con el artículo cargado, su código.</summary>
    [ObservableProperty]
    private string codigo = "";

    /// <summary>El del artículo cargado, aunque se esté escribiendo otro.</summary>
    public string CodigoCargado { get; set; } = "";

    /// <summary>En el renglón vacío, la celda donde se busca ocupa también la columna de la descripción.</summary>
    public int AnchoBusqueda => Cargado ? 1 : 2;

    [ObservableProperty]
    private string descripcion = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Total), nameof(Pendiente))]
    private decimal? cantidad;

    /// <summary>Lo que falta entregar: lo pedido menos lo ya facturado. No se escribe.</summary>
    public decimal Pendiente => Math.Max(0, (Cantidad ?? 0) - Facturado);

    /// <summary>De lo pendiente, lo que hay para entregar: lo que va a traer la factura. Arranca en 0.</summary>
    [ObservableProperty]
    private decimal? preparado;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Total))]
    private decimal? bonificacion;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Total))]
    private decimal? precioUnitario;

    /// <summary>Lo que ya se facturó: no se puede bajar de ahí ni borrar el renglón.</summary>
    public decimal Facturado { get; init; }

    public bool TieneFacturado => Facturado > 0;

    public bool Cargado => ArticuloId is not null;

    public DatosFila Datos => new(CodigoCargado, Descripcion, null, Cantidad, Bonificacion, PrecioUnitario, Total);

    public decimal Total => CalculadoraComprobante.Redondear((Cantidad ?? 0) * (PrecioUnitario ?? 0) * (1 - (Bonificacion ?? 0) / 100m));
}

/// <summary>
/// Planilla de notas de pedido, como en el sistema anterior: la lista de pedidos y, con doble clic, el pedido abierto.
/// Pendiente muestra lo que falta entregar; en Preparado (arranca en 0) se carga lo que hay para entregar: Enter
/// confirma y pasa al renglón siguiente. También se cambian artículos y cantidades y se borran renglones.
/// La factura (botón Pedidos) trae solo lo preparado.
/// </summary>
public sealed partial class PlanillaPedidosViewModel(IApiVentas api) : PestanaViewModel(Titulos.PlanillaPedidos, ""), IDependeDelModo
{
    /// <summary>Pide llevar el foco a una celda ("Codigo", "Cantidad", "Preparado") de un renglón, a "Lista" o a "Seleccion".</summary>
    public event Action<string, RenglonPlanilla?>? FocoPedido;

    public ObservableCollection<FilaNotaPedido> Notas { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AbrirCommand))]
    private FilaNotaPedido? seleccionada;

    [ObservableProperty]
    private string texto = "";

    public FiltroRango<DateTime?> Fechas { get; } = new();

    /// <summary>Las fechas filtran por la entrega prometida, no por la fecha del pedido.</summary>
    [ObservableProperty]
    private bool porEntrega;

    public ObservableCollection<VendedorDto> Vendedores { get; } = [];

    [ObservableProperty]
    private VendedorDto? vendedorElegido;

    [ObservableProperty]
    private bool verSinEmpezar = true;

    [ObservableProperty]
    private bool verEnProceso = true;

    [ObservableProperty]
    private bool verPreparados = true;

    [ObservableProperty]
    private bool verFinalizados;

    [ObservableProperty]
    private bool verAnulados;

    partial void OnVerSinEmpezarChanged(bool value) => _ = BuscarAsync();

    partial void OnVerEnProcesoChanged(bool value) => _ = BuscarAsync();

    partial void OnVerPreparadosChanged(bool value) => _ = BuscarAsync();

    partial void OnVerFinalizadosChanged(bool value) => _ = BuscarAsync();

    partial void OnVerAnuladosChanged(bool value) => _ = BuscarAsync();

    public ObservableCollection<LineaSumario> Sumario { get; } = [];

    /// <summary>Si hay más pedidos que los que entran en la lista.</summary>
    [ObservableProperty]
    private string? avisoCantidad;

    [RelayCommand]
    public async Task LimpiarFiltrosAsync()
    {
        Texto = "";
        Fechas.Todos = true;
        PorEntrega = false;
        VendedorElegido = null;
        await BuscarAsync();
    }

    // ---------- Pedido abierto ----------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Abierta), nameof(TextoNota), nameof(Editable))]
    [NotifyCanExecuteChangedFor(nameof(GuardarCommand), nameof(PedirAnularCommand))]
    private ComprobanteDto? nota;

    public bool Abierta => Nota is not null;

    /// <summary>Una nota anulada se mira, pero no se toca.</summary>
    public bool Editable => Nota is { Anulado: false };

    public string TextoNota => Nota is null ? "" : $"{Nota.NumeroCompleto} · {Nota.ClienteCodigo} {Nota.RazonSocial} · {Nota.Fecha:dd/MM/yyyy}" + (Nota.Anulado ? " · ANULADA" : "");

    public ObservableCollection<RenglonPlanilla> Renglones { get; } = [];

    [ObservableProperty]
    private DateTime? fechaEntrega;

    [ObservableProperty]
    private int? prioridad;

    [ObservableProperty]
    private string? transporte;

    [ObservableProperty]
    private string observaciones = "";

    /// <summary>Sin la tilde, el pedido puede crecer aunque el cliente supere su límite de crédito.</summary>
    [ObservableProperty]
    private bool validaCuentaCorriente = true;

    public ObservableCollection<string> Transportes { get; } = [];

    partial void OnFechaEntregaChanged(DateTime? value) => Cambios = true;

    partial void OnPrioridadChanged(int? value) => Cambios = true;

    partial void OnTransporteChanged(string? value) => Cambios = true;

    partial void OnObservacionesChanged(string value) => Cambios = true;

    partial void OnValidaCuentaCorrienteChanged(bool value) => Cambios = true;

    [ObservableProperty]
    private decimal total;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GuardarCommand))]
    private bool cambios;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GuardarCommand), nameof(AbrirCommand))]
    private bool ocupado;

    [ObservableProperty]
    private string? error;

    [ObservableProperty]
    private string? mensaje;

    public async Task IniciarAsync()
    {
        await BuscarAsync();
        foreach (var v in (await api.VendedoresAsync()).Valor ?? [])
        {
            Vendedores.Add(v);
        }

        foreach (var t in (await api.ListarTablaAsync("Transporte")).Valor ?? [])
        {
            Transportes.Add(t.Nombre);
        }
    }

    [RelayCommand]
    public async Task BuscarAsync()
    {
        Error = null;
        var resultado = await api.NotasPedidoAsync(new FiltroNotasPedidoDto(
            string.IsNullOrWhiteSpace(Texto) ? null : Texto.Trim(),
            Fechas.Desde is { } d ? DateOnly.FromDateTime(d) : null,
            Fechas.Hasta is { } h ? DateOnly.FromDateTime(h) : null,
            PorEntrega, VendedorElegido?.Usuario, VerSinEmpezar, VerEnProceso, VerFinalizados, VerAnulados, Preparados: VerPreparados));
        if (!resultado.Correcto)
        {
            Error = resultado.Error;
            return;
        }

        var antes = Seleccionada?.Nota.Id;
        Notas.Clear();
        foreach (var n in resultado.Valor!.Items)
        {
            Notas.Add(new FilaNotaPedido(n));
        }

        Seleccionada = Notas.FirstOrDefault(n => n.Nota.Id == antes) ?? Notas.FirstOrDefault();
        AvisoCantidad = resultado.Valor.Total > Notas.Count ? $"Se ven los {Notas.Count} más nuevos de {resultado.Valor.Total}: acotá con los filtros." : null;
        Sumario.Clear();
        foreach (var s in resultado.Valor.Sumario)
        {
            Sumario.Add(new LineaSumario(s.Estado switch
            {
                "SinEmpezar" => "Sin empezar",
                "EnProceso" => "En proceso",
                "Preparado" => "Preparados",
                "Finalizado" => "Finalizados",
                _ => "Anulados",
            }, s.Cantidad, s.Total));
        }

        if (Sumario.Count > 1)
        {
            Sumario.Add(new LineaSumario("Total", Sumario.Sum(s => s.Cantidad), Sumario.Sum(s => s.Total)));
        }
    }

    private bool PuedeAbrir() => !Ocupado && Seleccionada is not null;

    /// <summary>Doble clic o Enter en la lista: abre el pedido y lleva el foco al primer Preparado.</summary>
    [RelayCommand(CanExecute = nameof(PuedeAbrir))]
    public async Task AbrirAsync()
    {
        Error = null;
        Mensaje = null;
        if (Seleccionada is not { } fila)
        {
            return;
        }

        var resultado = await api.ObtenerComprobanteAsync(fila.Nota.Id);
        if (!resultado.Correcto)
        {
            Error = resultado.Error;
            return;
        }

        Cargar(resultado.Valor!);
        if (Nota!.Items.Count > 0)
        {
            Pedir("Preparado", Renglones[0]);
        }
    }

    private void Cargar(ComprobanteDto c)
    {
        foreach (var r in Renglones)
        {
            r.PropertyChanged -= AlCambiarRenglon;
        }

        Renglones.Clear();
        foreach (var i in c.Items)
        {
            Agregar(new RenglonPlanilla
            {
                ItemId = i.Id,
                ArticuloId = i.ArticuloId,
                Codigo = i.Codigo ?? "",
                CodigoCargado = i.Codigo ?? "",
                Descripcion = i.Descripcion,
                Cantidad = i.Cantidad,
                Preparado = Math.Max(0, i.CantidadConfirmada - i.CantidadFacturada),
                Bonificacion = i.Bonificacion == 0 ? null : i.Bonificacion,
                PrecioUnitario = i.PrecioUnitario,
                Facturado = i.CantidadFacturada,
            });
        }

        Agregar(new RenglonPlanilla());
        FechaEntrega = c.FechaEntrega?.ToDateTime(TimeOnly.MinValue);
        Prioridad = c.Prioridad;
        if (c.Transporte is not null && !Transportes.Contains(c.Transporte))
        {
            Transportes.Add(c.Transporte); // se dio de baja después de cargar el pedido
        }

        Transporte = c.Transporte;
        Observaciones = c.Observaciones ?? "";
        ValidaCuentaCorriente = c.ValidaCuentaCorriente;
        MostrarAnular = false;
        Nota = c;
        Total = c.Total;
        Cambios = false;
    }

    private void Agregar(RenglonPlanilla r)
    {
        r.PropertyChanged += AlCambiarRenglon;
        Renglones.Add(r);
    }

    private void AlCambiarRenglon(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(RenglonPlanilla.Total) or nameof(RenglonPlanilla.Cargado)))
        {
            Cambios = true;
        }

        if (e.PropertyName is nameof(RenglonPlanilla.Total) or nameof(RenglonPlanilla.Cargado))
        {
            Total = Renglones.Where(r => r.Cargado).Sum(r => r.Total);
        }
    }

    /// <summary>Volver a la lista (Esc).</summary>
    /// <summary>La nota tal como está guardada (o solo lo pendiente, con la otra plantilla).</summary>
    [RelayCommand]
    public void Imprimir()
    {
        if (Nota is not null)
        {
            PedirImpresion(ClaseImpreso.Venta, Nota.Id);
        }
    }

    [RelayCommand]
    public async Task VolverAsync()
    {
        Nota = null;
        MostrarSeleccion = false;
        renglonEnBusqueda = null;
        Renglones.Clear();
        Cambios = false;
        await BuscarAsync();
        Pedir("Lista");
    }

    // ---------- Buscar un artículo ----------

    public ObservableCollection<ArticuloVentaDto> Resultados { get; } = [];

    [ObservableProperty]
    private ArticuloVentaDto? resultado;

    [ObservableProperty]
    private bool mostrarSeleccion;

    /// <summary>El renglón que abrió "Selección de artículos".</summary>
    private RenglonPlanilla? renglonEnBusqueda;

    /// <summary>
    /// Enter en la celda donde se busca (renglón nuevo o cambio de artículo): código propio, código de origen o palabras de la
    /// descripción. Si coincide uno solo se carga; si no, abre "Selección de artículos".
    /// </summary>
    public async Task BuscarArticuloAsync(RenglonPlanilla fila)
    {
        Error = null;
        if (Nota is null)
        {
            return;
        }

        var texto = fila.Codigo.Trim();
        if (fila.Cargado && (texto.Length == 0 || texto == fila.CodigoCargado))
        {
            fila.Codigo = fila.CodigoCargado;
            Pedir("Cantidad", fila);
            return;
        }

        if (texto.Length == 0)
        {
            return;
        }

        var r = await api.BuscarArticulosVentaAsync(texto, Nota.ClienteId);
        if (!r.Correcto)
        {
            Error = r.Error;
            return;
        }

        switch (r.Valor!.Articulos.Count)
        {
            case 0:
                Error = BuscadorArticuloViewModel.SinResultados(texto);
                break;
            case 1:
                UsarArticulo(fila, r.Valor.Articulos[0]);
                break;
            default:
                Resultados.Clear();
                foreach (var a in r.Valor.Articulos)
                {
                    Resultados.Add(a);
                }

                renglonEnBusqueda = fila;
                Resultado = Resultados[0];
                MostrarSeleccion = true;
                Pedir("Seleccion");
                break;
        }
    }

    /// <summary>Enter o doble clic en la selección de artículos.</summary>
    public void ElegirArticulo()
    {
        if (Resultado is not { } elegido || renglonEnBusqueda is not { } fila)
        {
            CancelarSeleccion();
            return;
        }

        MostrarSeleccion = false;
        renglonEnBusqueda = null;
        UsarArticulo(fila, elegido);
    }

    public void CancelarSeleccion()
    {
        MostrarSeleccion = false;
        if (renglonEnBusqueda is { } fila)
        {
            Restaurar(fila);
            Pedir("Codigo", fila);
        }

        renglonEnBusqueda = null;
    }

    /// <summary>No se cambió el artículo: vuelve el código que tenía.</summary>
    private static void Restaurar(RenglonPlanilla fila) => fila.Codigo = fila.Cargado ? fila.CodigoCargado : fila.Codigo;

    private void UsarArticulo(RenglonPlanilla fila, ArticuloVentaDto articulo)
    {
        if (fila.TieneFacturado && fila.ArticuloId != articulo.Id)
        {
            Error = $"{fila.Descripcion}: ya se facturó una parte, no se puede cambiar el artículo.";
            Restaurar(fila);
            Pedir("Codigo", fila);
            return;
        }

        var nuevo = !fila.Cargado;
        fila.ArticuloId = articulo.Id;
        fila.Codigo = fila.CodigoCargado = articulo.Codigo;
        fila.Descripcion = articulo.Descripcion;
        fila.PrecioUnitario = Nota!.PreciosConIva ? articulo.PrecioConIva : articulo.PrecioNeto;
        if (nuevo)
        {
            fila.Cantidad = 1;
            fila.Preparado = 0;
            fila.Bonificacion = articulo.Bonificacion == 0 ? null : articulo.Bonificacion;
            if (fila == Renglones.Last())
            {
                Agregar(new RenglonPlanilla());
            }
        }

        Pedir("Cantidad", fila);
    }

    /// <summary>Enter en la cantidad: pasa al preparado del mismo renglón.</summary>
    public void ConfirmarCantidad(RenglonPlanilla fila) => Pedir("Preparado", fila);

    /// <summary>Enter en un preparado en 0, sin haber escrito: pone todo lo pendiente.</summary>
    /// <returns>false si ya tenía algo cargado o no queda nada pendiente.</returns>
    public bool PrepararPendiente(RenglonPlanilla fila)
    {
        if (fila.Preparado is not (null or 0) || fila.Pendiente == 0)
        {
            return false;
        }

        fila.Preparado = fila.Pendiente;
        return true;
    }

    /// <summary>Enter en el preparado: lo controla y pasa al preparado del renglón siguiente.</summary>
    public void ConfirmarPreparado(RenglonPlanilla fila)
    {
        Error = null;
        if (fila.Preparado is < 0 || fila.Preparado > fila.Pendiente)
        {
            Error = $"{fila.Codigo}: lo preparado va de 0 a lo pendiente ({fila.Pendiente:0.###}).";
            Pedir("Preparado", fila);
            return;
        }

        var siguiente = Renglones.Skip(Renglones.IndexOf(fila) + 1).FirstOrDefault();
        if (siguiente is null)
        {
            return;
        }

        Pedir(siguiente.Cargado ? "Preparado" : "Codigo", siguiente);
    }

    /// <summary>Todo lo pendiente queda preparado (cuando hay de todo).</summary>
    [RelayCommand]
    public void ConfirmarTodo()
    {
        foreach (var r in Renglones.Where(r => r.Cargado))
        {
            r.Preparado = r.Pendiente;
        }
    }

    /// <summary>Ctrl+Supr o ✕: borra el renglón (si no tiene nada facturado).</summary>
    [RelayCommand]
    public void QuitarRenglon(RenglonPlanilla? fila)
    {
        if (fila is null || !fila.Cargado)
        {
            return;
        }

        if (fila.TieneFacturado)
        {
            Error = $"{fila.Codigo}: ya se facturó una parte, no se puede borrar el renglón.";
            return;
        }

        var indice = Renglones.IndexOf(fila);
        fila.PropertyChanged -= AlCambiarRenglon;
        Renglones.Remove(fila);
        Cambios = true;
        Total = Renglones.Where(r => r.Cargado).Sum(r => r.Total);
        Pedir("Codigo", Renglones[Math.Min(indice, Renglones.Count - 1)]);
    }

    // ---------- Anular ----------

    /// <summary>"¿Anular el pedido?", con Sí y No.</summary>
    [ObservableProperty]
    private bool mostrarAnular;

    [ObservableProperty]
    private string motivoAnulacion = "";

    [RelayCommand(CanExecute = nameof(Editable))]
    public void PedirAnular()
    {
        MotivoAnulacion = "";
        MostrarAnular = true;
    }

    [RelayCommand]
    public void NoAnular() => MostrarAnular = false;

    [RelayCommand]
    public async Task AnularAsync()
    {
        MostrarAnular = false;
        Error = null;
        Mensaje = null;
        var resultado = await api.AnularComprobanteAsync(Nota!.Id, MotivoAnulacion);
        if (!resultado.Correcto)
        {
            Error = resultado.Error;
            return;
        }

        Cargar(resultado.Valor!);
        Mensaje = $"{resultado.Valor!.NumeroCompleto} anulada.";
    }

    private bool PuedeGuardar() => !Ocupado && Editable && Cambios;

    /// <summary>F12 o Guardar: graba lo preparado y las correcciones.</summary>
    [RelayCommand(CanExecute = nameof(PuedeGuardar))]
    public async Task GuardarAsync()
    {
        Error = null;
        Mensaje = null;
        var cargados = Renglones.Where(r => r.Cargado).ToList();
        foreach (var r in cargados)
        {
            if (r.Cantidad is not > 0)
            {
                Error = $"{r.Codigo}: la cantidad tiene que ser mayor a cero.";
                Pedir("Cantidad", r);
                return;
            }

            if (r.Preparado is < 0 || r.Preparado > r.Pendiente)
            {
                Error = $"{r.Codigo}: lo preparado va de 0 a lo pendiente ({r.Pendiente:0.###}).";
                Pedir("Preparado", r);
                return;
            }
        }

        var datos = new EditarNotaPedidoDto(cargados
            .Select(r => new RenglonNotaPedidoDto(r.ItemId, r.ArticuloId, r.Cantidad!.Value, r.Facturado + (r.Preparado ?? 0), r.Bonificacion ?? 0, r.PrecioUnitario))
            .ToList(),
            new CabeceraNotaPedidoDto(FechaEntrega is { } f ? DateOnly.FromDateTime(f) : null, Prioridad, Transporte, Observaciones,
                ValidaCuentaCorriente));
        Ocupado = true;
        try
        {
            var resultado = await api.EditarNotaPedidoAsync(Nota!.Id, datos);
            if (!resultado.Correcto)
            {
                Error = resultado.Error;
                return;
            }

            Cargar(resultado.Valor!);
            Mensaje = $"{resultado.Valor!.NumeroCompleto} guardada. Lo preparado ya se puede facturar.";
        }
        finally
        {
            Ocupado = false;
        }
    }

    private void Pedir(string campo, RenglonPlanilla? fila = null) => FocoPedido?.Invoke(campo, fila);
}
