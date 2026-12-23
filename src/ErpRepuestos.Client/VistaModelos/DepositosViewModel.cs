using CommunityToolkit.Mvvm.ComponentModel;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Configuracion;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Configuración → Empresa → Depósitos: dónde se guarda la mercadería.</summary>
public sealed partial class DepositosViewModel(IApiEmpresa api) : ListaAbmViewModel<DepositoFichaDto>(Titulos.Depositos, "")
{
    [ObservableProperty]
    private string nombre = "";

    [ObservableProperty]
    private string? direccion;

    [ObservableProperty]
    private bool principal;

    protected override object Datos => new GuardarDepositoDto(Nombre.Trim(), Direccion ?? "", Principal);

    public override string TituloFicha => EsNuevo ? "Depósito nuevo" : Seleccionado?.Nombre ?? "Ficha del depósito";

    public override string TextoNuevo => "Nuevo depósito";

    public override string AyudaBusqueda => "Buscar por nombre o dirección";

    protected override Guid IdDe(DepositoFichaDto item) => item.Id;

    protected override bool EstaActivo(DepositoFichaDto item) => item.Activo;

    protected override IEnumerable<string?> Textos(DepositoFichaDto item) => [item.Nombre, item.Direccion];

    protected override Task<ResultadoApi<IReadOnlyList<DepositoFichaDto>>> PedirAsync() => api.FichasDepositosAsync();

    protected override void Restaurar() =>
        (Nombre, Direccion, Principal) = (Seleccionado?.Nombre ?? "", Seleccionado?.Direccion, Seleccionado?.Principal ?? false);

    protected override async Task<Enviado> EnviarAsync() =>
        Listo(await api.GuardarDepositoAsync(EsNuevo ? null : Seleccionado!.Id, (GuardarDepositoDto)Datos), "Depósito guardado.");

    protected override async Task<Enviado> CambiarActivoAsync(bool activo) =>
        Listo(await api.CambiarActivoDepositoAsync(Seleccionado!.Id, activo), activo ? "Depósito reactivado." : "Depósito eliminado.");
}
