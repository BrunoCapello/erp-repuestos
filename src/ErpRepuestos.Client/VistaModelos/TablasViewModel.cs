using CommunityToolkit.Mvvm.ComponentModel;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Domain.Configuracion;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Las opciones de un combo de los comprobantes (clases, cuentas, transportes) con su alta, cambio y baja.</summary>
public sealed partial class TablaAuxiliar(IApiVentas api, TipoTabla tipo, string titulo, string uno, string ayuda) : ListaAbmViewModel<ItemTablaDto>(titulo, "")
{
    public string Ayuda { get; } = ayuda;

    /// <summary>Los campos dinámicos no se eligen: no tienen opción por defecto.</summary>
    public bool TienePorDefecto { get; } = tipo is not (TipoTabla.CampoDinamico or TipoTabla.Banco or TipoTabla.Zona);

    /// <summary>El de un banco no se inventa: es el que va impreso en el cheque.</summary>
    public string AyudaCodigo { get; } = tipo == TipoTabla.Banco ? "3 cifras" : "Automático";

    /// <summary>Vacío: el servidor le pone el número que sigue.</summary>
    [ObservableProperty]
    private string codigo = "";

    [ObservableProperty]
    private string nombre = "";

    /// <summary>La que viene elegida en un comprobante nuevo.</summary>
    [ObservableProperty]
    private bool porDefecto;

    protected override object Datos => new GuardarItemTablaDto(string.IsNullOrWhiteSpace(Codigo) ? null : Codigo.Trim(), Nombre.Trim(), PorDefecto);

    public override string TituloFicha => EsNuevo ? TextoNuevo : Seleccionado?.Nombre ?? Titulo;

    public override string TextoNuevo => $"Agregar {uno}";

    public override string AyudaBusqueda => "Buscar por código o nombre";

    protected override Guid IdDe(ItemTablaDto item) => item.Id;

    protected override bool EstaActivo(ItemTablaDto item) => item.Activo;

    protected override IEnumerable<string?> Textos(ItemTablaDto item) => [item.Codigo, item.Nombre];

    protected override Task<ResultadoApi<IReadOnlyList<ItemTablaDto>>> PedirAsync() => api.ListarTablaAsync(tipo.ToString(), inactivos: true);

    protected override void Restaurar() =>
        (Codigo, Nombre, PorDefecto) = (Seleccionado?.Codigo ?? "", Seleccionado?.Nombre ?? "", Seleccionado?.PorDefecto ?? false);

    /// <summary>Se guardó, se eliminó o se reactivó una.</summary>
    public event Action? Cambio;

    private Enviado Avisando(ResultadoApi<ItemTablaDto> r, string mensaje)
    {
        if (r.Correcto)
        {
            Cambio?.Invoke();
        }

        return Listo(r, mensaje);
    }

    protected override async Task<Enviado> EnviarAsync() =>
        Avisando(await api.GuardarItemTablaAsync(tipo.ToString(), EsNuevo ? null : Seleccionado!.Id, (GuardarItemTablaDto)Datos), "Guardado.");

    protected override async Task<Enviado> CambiarActivoAsync(bool activo) =>
        Avisando(await api.CambiarActivoItemTablaAsync(tipo.ToString(), Seleccionado!.Id, activo), activo ? "Reactivado." : "Eliminado.");
}

/// <summary>Configuración → Empresa → Tablas auxiliares: las opciones de los combos de la factura, una solapa por tabla.</summary>
public sealed class TablasViewModel : PestanaViewModel
{
    private readonly IReadOnlyList<TablaAuxiliar> auxiliares;
    private readonly SucursalesBancoViewModel sucursales;

    public TablasViewModel(IApiVentas api, IApiFondos fondos)
        : base(Titulos.Tablas, "")
    {
        var bancos = new TablaAuxiliar(api, TipoTabla.Banco, "Bancos", "banco", "Los que se ofrecen al cargar un cheque o una cuenta. El código es el número del banco: las 3 primeras cifras del cheque.");
        auxiliares =
        [
            new(api, TipoTabla.ClaseComprobante, "Clases de comprobante", "clase", "Ej. Bienes de cambio, Servicios."),
            new(api, TipoTabla.CuentaContable, "Cuentas contables", "cuenta", "Ej. Ventas, Fletes. Se eligen en la factura y en Otras cuentas."),
            new(api, TipoTabla.Transporte, "Transportes", "transporte", "Quién lleva la mercadería."),
            new(api, TipoTabla.Zona, "Zonas", "zona", "Zonas de reparto o de venta de los clientes."),
            bancos,
            new(api, TipoTabla.CampoDinamico, "Campos dinámicos", "campo", "Datos propios que se cargan en cada comprobante, ej. Patente."),
        ];
        sucursales = new SucursalesBancoViewModel(fondos);
        bancos.Cambio += () => _ = sucursales.TraerBancosAsync();
        var lugar = 1 + auxiliares.ToList().IndexOf(bancos);
        Tablas = [.. auxiliares.Take(lugar), sucursales, .. auxiliares.Skip(lugar)];
    }

    public IReadOnlyList<PestanaViewModel> Tablas { get; }

    public Task IniciarAsync() => Task.WhenAll([.. auxiliares.Select(t => t.IniciarAsync()), sucursales.TraerBancosAsync()]);
}
