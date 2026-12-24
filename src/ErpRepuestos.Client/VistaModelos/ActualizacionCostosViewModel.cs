using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Domain.Articulos;

namespace ErpRepuestos.Client.VistaModelos;

public sealed record OpcionRedondeo(decimal Valor, string Texto)
{
    public override string ToString() => Texto;
}

/// <summary>
/// Sube o baja el costo de muchos artículos a la vez. Se arma el filtro, se mira la vista previa
/// y recién ahí se puede aplicar, con una confirmación. Cambiar cualquier dato descarta la vista previa.
/// </summary>
public partial class ActualizacionCostosViewModel(IApiArticulos api)
    : PestanaViewModel(Titulos.ActualizacionCostos, "Actualización masiva de costos.")
{
    public static IReadOnlyList<OpcionTexto> Monedas { get; } =
        [new("", "Pesos y dólares"), new(nameof(Domain.Articulos.Moneda.Pesos), "Solo pesos"), new(nameof(Domain.Articulos.Moneda.Dolares), "Solo dólares")];

    public static IReadOnlyList<OpcionRedondeo> Redondeos { get; } =
        [new(0.01m, "Centavos (0,01)"), new(0.1m, "Un decimal (0,1)"), new(1m, "Entero (1)"), new(10m, "Decena (10)"), new(100m, "Centena (100)")];

    public ObservableCollection<Opcion> Rubros { get; } = [];
    public ObservableCollection<Opcion> Familias { get; } = [];
    public ObservableCollection<Opcion> Marcas { get; } = [];
    public ObservableCollection<CambioCostoDto> Muestra { get; } = [];

    /// <summary>Se escribe el código o el nombre. Vacío: todos.</summary>
    public FiltroProveedor Proveedor { get; } = new();

    [ObservableProperty] private Opcion? rubro;
    [ObservableProperty] private Opcion? familia;
    [ObservableProperty] private Opcion? marca;
    [ObservableProperty] private OpcionTexto moneda = Monedas[0];
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(VistaPreviaCommand))] private decimal? porcentaje;
    [ObservableProperty] private OpcionRedondeo redondeo = Redondeos[0];

    /// <summary>Cuántos artículos cambiarían según la última vista previa; null si no hay vista previa vigente.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HayVistaPrevia), nameof(TextoVistaPrevia), nameof(TextoConfirmacion))]
    [NotifyCanExecuteChangedFor(nameof(AplicarCommand))]
    private int? cantidad;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AplicarCommand), nameof(ConfirmarCommand), nameof(CancelarCommand))]
    private bool confirmando;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(VistaPreviaCommand), nameof(AplicarCommand), nameof(ConfirmarCommand))]
    private bool ocupado;

    [ObservableProperty] private string? mensaje;
    [ObservableProperty] private string? error;

    public bool HayVistaPrevia => Cantidad is not null;

    public string TextoVistaPrevia => Cantidad switch
    {
        null => "",
        0 => "Ningún artículo cambia con estos datos.",
        1 => "Cambia 1 artículo.",
        var n when n > Muestra.Count => $"Cambian {n} artículos. Se muestran los primeros {Muestra.Count}.",
        var n => $"Cambian {n} artículos.",
    };

    public string TextoConfirmacion => $"Se va a modificar el costo de {Cantidad} artículo(s). ¿Confirmás?";

    public async Task IniciarAsync()
    {
        await Llenar("rubros", Rubros);
        await Llenar("familias", Familias);
        await Llenar("marcas", Marcas);
        Rubro = Rubros[0];
        Familia = Familias[0];
        Marca = Marcas[0];
        var proveedores = await api.ProveedoresDeArticulosAsync();
        Error ??= proveedores.Error;
        Proveedor.Cargar((proveedores.Valor ?? []).Select(p => new Opcion(p.Id, FiltroProveedor.Rotulo(p.Codigo, p.RazonSocial))));
        Proveedor.PropertyChanged += (_, _) => Descartar();

        async Task Llenar(string tipo, ObservableCollection<Opcion> destino)
        {
            destino.Clear();
            destino.Add(new Opcion(null, "Todos"));
            var lista = await api.ListarClasificacionAsync(tipo, inactivos: false);
            Error ??= lista.Error;
            foreach (var c in lista.Valor ?? [])
            {
                destino.Add(new Opcion(c.Id, c.Nombre));
            }
        }
    }

    partial void OnRubroChanged(Opcion? value) => Descartar();
    partial void OnFamiliaChanged(Opcion? value) => Descartar();
    partial void OnMarcaChanged(Opcion? value) => Descartar();
    partial void OnMonedaChanged(OpcionTexto value) => Descartar();
    partial void OnPorcentajeChanged(decimal? value) => Descartar();
    partial void OnRedondeoChanged(OpcionRedondeo value) => Descartar();

    [RelayCommand(CanExecute = nameof(PuedeVerPrevia))]
    private async Task VistaPreviaAsync()
    {
        // Un proveedor mal escrito no puede terminar en "todos": cambiaría el costo de todo el catálogo.
        if (Proveedor.Invalido)
        {
            Mensaje = null;
            Error = $"Elegí el proveedor de la lista: \"{Proveedor.Valor}\" no es el código ni el nombre de uno solo.";
            return;
        }

        Ocupado = true;
        Mensaje = null;
        try
        {
            var resultado = await api.VistaPreviaCostosAsync(Pedido());
            Error = resultado.Error;
            Muestra.Clear();
            foreach (var c in resultado.Valor?.Muestra ?? [])
            {
                Muestra.Add(c);
            }

            Cantidad = resultado.Valor?.Cantidad;
        }
        finally
        {
            Ocupado = false;
        }
    }

    [RelayCommand(CanExecute = nameof(PuedeAplicar))]
    private void Aplicar() => Confirmando = true;

    [RelayCommand(CanExecute = nameof(PuedeConfirmar))]
    private async Task ConfirmarAsync()
    {
        Ocupado = true;
        try
        {
            var resultado = await api.ActualizarCostosAsync(Pedido());
            Error = resultado.Error;
            Confirmando = false;
            if (resultado.Correcto)
            {
                Descartar();
                Mensaje = $"Listo: se actualizó el costo de {resultado.Valor!.Actualizados} artículo(s).";
            }
        }
        finally
        {
            Ocupado = false;
        }
    }

    [RelayCommand(CanExecute = nameof(Confirmando))]
    private void Cancelar() => Confirmando = false;

    private ActualizacionCostosDto Pedido() => new(
        Rubro?.Id, Familia?.Id, Marca?.Id,
        string.IsNullOrEmpty(Moneda.Valor) ? null : Moneda.Valor,
        Porcentaje ?? 0, Redondeo.Valor, Proveedor.Id);

    private void Descartar()
    {
        Cantidad = null;
        Confirmando = false;
        Muestra.Clear();
    }

    private bool PuedeVerPrevia() => !Ocupado && Porcentaje is { } p && p != 0;

    private bool PuedeAplicar() => !Ocupado && !Confirmando && Cantidad > 0;

    private bool PuedeConfirmar() => !Ocupado && Confirmando;
}
