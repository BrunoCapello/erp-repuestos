using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Ventas;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Una fila de la planilla: una nota de pedido con lo pedido, lo confirmado y lo facturado.</summary>
public sealed record FilaNotaPedido(NotaPedidoResumenDto Nota)
{
    public string Estado => Nota.Anulado ? "Anulada"
        : Nota.Facturado >= Nota.Pedido ? "Facturada"
        : Nota.Confirmado == 0 ? "Sin confirmar"
        : Nota.Confirmado < Nota.Pedido ? "Confirmada en parte"
        : "Confirmada";

    public bool SinConfirmar => !Nota.Anulado && Nota.Confirmado == 0;
}

/// <summary>Un renglón de la nota de pedido abierta en la planilla. El último, vacío, sirve para agregar un artículo.</summary>
public sealed partial class RenglonPlanilla : ObservableObject
{
    public long? ItemId { get; init; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Cargado))]
    private Guid? articuloId;

    [ObservableProperty]
    private string codigo = "";

    [ObservableProperty]
    private string descripcion = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Total))]
    private decimal? cantidad;

    /// <summary>Lo que hay para entregar: lo que va a traer la factura. Arranca en 0.</summary>
    [ObservableProperty]
    private decimal? pendiente;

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

    public decimal Total => CalculadoraComprobante.Redondear((Cantidad ?? 0) * (PrecioUnitario ?? 0) * (1 - (Bonificacion ?? 0) / 100m));
}

/// <summary>
/// Planilla de notas de pedido, como en el sistema anterior: la lista de pedidos y, con doble clic, el pedido abierto.
/// En la columna Pendiente (arranca en 0) se carga lo que hay para entregar: el primer Enter selecciona, el segundo
/// confirma y pasa al renglón siguiente. También se cambian artículos y cantidades y se borran renglones.
/// La factura (botón Pedidos) trae solo lo confirmado.
/// </summary>
public sealed partial class PlanillaPedidosViewModel(IApiVentas api) : PestanaViewModel(Titulos.PlanillaPedidos, "")
{
    /// <summary>Pide llevar el foco a una celda ("Codigo", "Cantidad", "Pendiente") de un renglón, o a "Lista".</summary>
    public event Action<string, RenglonPlanilla?>? FocoPedido;

    public ObservableCollection<FilaNotaPedido> Notas { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AbrirCommand))]
    private FilaNotaPedido? seleccionada;

    [ObservableProperty]
    private string texto = "";

    [ObservableProperty]
    private bool incluirTerminadas;

    partial void OnIncluirTerminadasChanged(bool value) => _ = BuscarAsync();

    // ---------- Pedido abierto ----------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Abierta), nameof(TextoNota))]
    [NotifyCanExecuteChangedFor(nameof(GuardarCommand))]
    private ComprobanteDto? nota;

    public bool Abierta => Nota is not null;

    public string TextoNota => Nota is null ? "" : $"{Nota.NumeroCompleto} · {Nota.ClienteCodigo} {Nota.RazonSocial} · {Nota.Fecha:dd/MM/yyyy}";

    public ObservableCollection<RenglonPlanilla> Renglones { get; } = [];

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

    public async Task IniciarAsync() => await BuscarAsync();

    [RelayCommand]
    public async Task BuscarAsync()
    {
        Error = null;
        var resultado = await api.NotasPedidoAsync(Texto, IncluirTerminadas);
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
    }

    private bool PuedeAbrir() => !Ocupado && Seleccionada is not null;

    /// <summary>Doble clic o Enter en la lista: abre el pedido y lleva el foco al primer Pendiente.</summary>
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
            Pedir("Pendiente", Renglones[0]);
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
                Descripcion = i.Descripcion,
                Cantidad = i.Cantidad,
                Pendiente = i.CantidadConfirmada,
                Bonificacion = i.Bonificacion == 0 ? null : i.Bonificacion,
                PrecioUnitario = i.PrecioUnitario,
                Facturado = i.CantidadFacturada,
            });
        }

        Agregar(new RenglonPlanilla());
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
    [RelayCommand]
    public async Task VolverAsync()
    {
        Nota = null;
        Renglones.Clear();
        Cambios = false;
        await BuscarAsync();
        Pedir("Lista");
    }

    /// <summary>Enter en el código: trae el artículo (renglón nuevo o cambio de artículo).</summary>
    public async Task BuscarCodigoAsync(RenglonPlanilla fila)
    {
        Error = null;
        if (Nota is null)
        {
            return;
        }

        var codigo = fila.Codigo.Trim();
        if (codigo.Length == 0)
        {
            return;
        }

        var resultado = await api.ArticuloVentaPorCodigoAsync(codigo, Nota.ClienteId);
        if (!resultado.Correcto)
        {
            Error = resultado.Error;
            return;
        }

        if (resultado.Valor is not { } articulo)
        {
            Error = $"No hay ningún artículo activo con el código {codigo}.";
            return;
        }

        if (fila.TieneFacturado && fila.ArticuloId != articulo.Id)
        {
            Error = $"{fila.Descripcion}: ya se facturó una parte, no se puede cambiar el artículo.";
            return;
        }

        var nuevo = !fila.Cargado;
        fila.ArticuloId = articulo.Id;
        fila.Codigo = articulo.Codigo;
        fila.Descripcion = articulo.Descripcion;
        fila.PrecioUnitario = Nota.PreciosConIva ? articulo.PrecioConIva : articulo.PrecioNeto;
        if (nuevo)
        {
            fila.Cantidad = 1;
            fila.Pendiente = 0;
            if (fila == Renglones.Last())
            {
                Agregar(new RenglonPlanilla());
            }
        }

        Pedir("Cantidad", fila);
    }

    /// <summary>Segundo Enter en la cantidad: pasa al pendiente del mismo renglón.</summary>
    public void ConfirmarCantidad(RenglonPlanilla fila) => Pedir("Pendiente", fila);

    /// <summary>Segundo Enter en el pendiente: lo controla y pasa al pendiente del renglón siguiente.</summary>
    public void ConfirmarPendiente(RenglonPlanilla fila)
    {
        Error = null;
        if (fila.Pendiente is < 0 || fila.Pendiente > fila.Cantidad)
        {
            Error = $"{fila.Codigo}: el pendiente va de 0 a lo pedido ({fila.Cantidad:0.###}).";
            Pedir("Pendiente", fila);
            return;
        }

        var siguiente = Renglones.Skip(Renglones.IndexOf(fila) + 1).FirstOrDefault();
        if (siguiente is null)
        {
            return;
        }

        Pedir(siguiente.Cargado ? "Pendiente" : "Codigo", siguiente);
    }

    /// <summary>Todo lo pedido queda confirmado (cuando hay de todo).</summary>
    [RelayCommand]
    public void ConfirmarTodo()
    {
        foreach (var r in Renglones.Where(r => r.Cargado))
        {
            r.Pendiente = r.Cantidad;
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

    private bool PuedeGuardar() => !Ocupado && Abierta && Cambios;

    /// <summary>F12 o Guardar: graba lo confirmado y las correcciones.</summary>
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

            if (r.Pendiente is < 0 || r.Pendiente > r.Cantidad)
            {
                Error = $"{r.Codigo}: el pendiente va de 0 a lo pedido ({r.Cantidad:0.###}).";
                Pedir("Pendiente", r);
                return;
            }
        }

        var datos = new EditarNotaPedidoDto(cargados
            .Select(r => new RenglonNotaPedidoDto(r.ItemId, r.ArticuloId, r.Cantidad!.Value, r.Pendiente ?? 0, r.Bonificacion ?? 0, r.PrecioUnitario))
            .ToList());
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
            Mensaje = $"{resultado.Valor!.NumeroCompleto} guardada. Lo confirmado ya se puede facturar.";
        }
        finally
        {
            Ocupado = false;
        }
    }

    private void Pedir(string campo, RenglonPlanilla? fila = null) => FocoPedido?.Invoke(campo, fila);
}
