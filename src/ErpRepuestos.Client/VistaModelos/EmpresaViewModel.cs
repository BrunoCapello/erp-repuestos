using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Configuracion;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Datos de la empresa: lo que sale en el encabezado y el pie de todo lo que se imprime.</summary>
public sealed partial class EmpresaViewModel(IApiEmpresa api) : PestanaViewModel(Titulos.Empresa, "")
{
    public static IReadOnlyList<OpcionTexto> Condiciones { get; } =
        [new("ResponsableInscripto", "Responsable inscripto"), new("Monotributo", "Monotributo"), new("Exento", "Exento")];

    [ObservableProperty]
    private string nombre = "";

    [ObservableProperty]
    private string? razonSocial;

    [ObservableProperty]
    private string? cuit;

    [ObservableProperty]
    private OpcionTexto condicion = Condiciones[0];

    [ObservableProperty]
    private string? ingresosBrutos;

    [ObservableProperty]
    private DateTime? inicioActividades;

    [ObservableProperty]
    private string? direccion;

    [ObservableProperty]
    private string? localidad;

    [ObservableProperty]
    private string? provincia;

    [ObservableProperty]
    private string? codigoPostal;

    [ObservableProperty]
    private string? telefono;

    [ObservableProperty]
    private string? email;

    [ObservableProperty]
    private string? prefijoCodigo;

    [ObservableProperty]
    private string? pie;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HayLogo))]
    private byte[]? logo;

    public bool HayLogo => Logo is not null;

    [ObservableProperty]
    private string? error;

    [ObservableProperty]
    private string? mensaje;

    public async Task IniciarAsync()
    {
        var r = await api.EmpresaAsync();
        Error = r.Error;
        if (r.Correcto)
        {
            Mostrar(r.Valor!);
        }
    }

    [RelayCommand]
    public async Task GuardarAsync()
    {
        Mensaje = null;
        var r = await api.GuardarEmpresaAsync(new EmpresaDto(Nombre, RazonSocial, Cuit, Condicion.Valor, IngresosBrutos, InicioActividades.ADia(),
            Direccion, Localidad, Provincia, CodigoPostal, Telefono, Email, PrefijoCodigo, Pie, Logo));
        Error = r.Error;
        if (r.Correcto)
        {
            Mostrar(r.Valor!);
            Mensaje = "Datos guardados: ya salen en lo que se imprima.";
        }
    }

    [RelayCommand]
    public void QuitarLogo() => Logo = null;

    private void Mostrar(EmpresaDto e)
    {
        Nombre = e.Nombre;
        RazonSocial = e.RazonSocial;
        Cuit = e.Cuit;
        Condicion = Condiciones.FirstOrDefault(c => c.Valor == e.CondicionIva) ?? Condiciones[0];
        IngresosBrutos = e.IngresosBrutos;
        InicioActividades = e.InicioActividades.AFecha();
        Direccion = e.Direccion;
        Localidad = e.Localidad;
        Provincia = e.Provincia;
        CodigoPostal = e.CodigoPostal;
        Telefono = e.Telefono;
        Email = e.Email;
        PrefijoCodigo = e.PrefijoCodigo;
        Pie = e.Pie;
        Logo = e.Logo;
    }
}
