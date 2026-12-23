using CommunityToolkit.Mvvm.ComponentModel;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Contratos.Tesoreria;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Las sucursales de cada banco: se elige el banco y se ven y se cargan las suyas.</summary>
public sealed partial class SucursalesBancoViewModel(IApiFondos api) : ListaAbmViewModel<SucursalBancoDto>("Sucursales de bancos", "")
{
    [ObservableProperty]
    private IReadOnlyList<ItemTablaDto> bancos = [];

    [ObservableProperty]
    private ItemTablaDto? banco;

    [ObservableProperty]
    private string codigo = "";

    [ObservableProperty]
    private string nombre = "";

    [ObservableProperty]
    private string direccion = "";

    [ObservableProperty]
    private string telefono = "";

    protected override object Datos => Ficha(Seleccionado?.Activa ?? true);

    private GuardarSucursalBancoDto Ficha(bool activa) => new((Codigo ?? "").Trim(), (Nombre ?? "").Trim(), (Direccion ?? "").Trim(), (Telefono ?? "").Trim(), activa);

    public override string TituloFicha => EsNuevo ? $"Sucursal nueva de {Banco?.Nombre}" : Seleccionado?.Nombre ?? "Ficha de la sucursal";

    public override string TextoNuevo => "Nueva sucursal";

    public override string AyudaBusqueda => "Buscar por número, nombre o dirección";

    protected override Guid IdDe(SucursalBancoDto item) => item.Id;

    protected override bool EstaActivo(SucursalBancoDto item) => item.Activa;

    protected override IEnumerable<string?> Textos(SucursalBancoDto item) => [item.Codigo, item.Nombre, item.Direccion];

    private bool cambiandoBancos;

    partial void OnBancoChanged(ItemTablaDto? value)
    {
        if (!cambiandoBancos)
        {
            _ = ActualizarAsync();
        }
    }

    /// <summary>Se agregó o se cambió uno en la solapa de bancos.</summary>
    public Task TraerBancosAsync() => OcuparAsync(async () =>
    {
        var nuevos = (await api.BancosAsync()).Valor ?? Bancos;
        var elegido = Banco?.Id;
        cambiandoBancos = true;
        Bancos = nuevos;
        Banco = nuevos.FirstOrDefault(b => b.Id == elegido) ?? nuevos.FirstOrDefault();
        cambiandoBancos = false;
        if (Banco?.Id != elegido)
        {
            await CargarAsync(null);
        }
    });

    protected override async Task<ResultadoApi<IReadOnlyList<SucursalBancoDto>>> PedirAsync()
    {
        while (Banco is { } pedido)
        {
            var r = await api.SucursalesBancoAsync(pedido.Id, inactivas: true);
            if (pedido.Id == Banco?.Id)
            {
                return r; // Si mientras tanto se eligió otro banco, se piden las de ese.
            }
        }

        return ResultadoApi<IReadOnlyList<SucursalBancoDto>>.Ok([]);
    }

    protected override void Restaurar()
    {
        var s = Seleccionado;
        (Codigo, Nombre, Direccion, Telefono) = (s?.Codigo ?? "", s?.Nombre ?? "", s?.Direccion ?? "", s?.Telefono ?? "");
    }

    protected override string? Revisar() => Banco is null ? "Elegí el banco." : null;

    protected override async Task<Enviado> EnviarAsync() =>
        Listo(await api.GuardarSucursalBancoAsync(Banco!.Id, EsNuevo ? null : Seleccionado!.Id, (GuardarSucursalBancoDto)Datos), "Sucursal guardada.");

    protected override async Task<Enviado> CambiarActivoAsync(bool activo) =>
        Listo(await api.GuardarSucursalBancoAsync(Banco!.Id, Seleccionado!.Id, Ficha(activo)), activo ? "Sucursal reactivada." : "Sucursal eliminada.");
}
