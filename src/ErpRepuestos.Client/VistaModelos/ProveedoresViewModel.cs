using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Compras;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Maestro de proveedores: listado a la izquierda y ficha a la derecha, como las demás pantallas de datos.</summary>
public partial class ProveedoresViewModel(IApiCompras api, bool puedeEditar) : AbmViewModel(Titulos.Proveedores, "", puedeEditar)
{
    public const int TamanoPagina = 50;

    private int ultimaBusqueda;
    private Guid? ultimo;
    private bool sinCargarFicha;

    public static IReadOnlyList<OpcionTexto> Condiciones => ClientesViewModel.Condiciones;

    public ObservableCollection<ProveedorResumenDto> Proveedores { get; } = [];

    public ObservableCollection<string> Clases { get; } = [];

    public ObservableCollection<string> Transportes { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoPagina))]
    [NotifyCanExecuteChangedFor(nameof(AnteriorCommand), nameof(SiguienteCommand))]
    private int total;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoPagina))]
    [NotifyCanExecuteChangedFor(nameof(AnteriorCommand), nameof(SiguienteCommand))]
    private int pagina = 1;

    [ObservableProperty] private ProveedorResumenDto? seleccionado;

    [ObservableProperty]
    private ProveedorDto? ficha;

    // Campos de la ficha
    [ObservableProperty] private string? codigo;
    [ObservableProperty] private string? razonSocial;
    [ObservableProperty] private string? nombreFantasia;
    [ObservableProperty] private string? cuit;
    [ObservableProperty] private OpcionTexto? condicionIva = Condiciones[0];
    [ObservableProperty] private string? ingresosBrutos;
    [ObservableProperty] private string? direccion;
    [ObservableProperty] private string? localidad;
    [ObservableProperty] private string? provincia;
    [ObservableProperty] private string? codigoPostal;
    [ObservableProperty] private string? telefono;
    [ObservableProperty] private string? fax;
    [ObservableProperty] private string? contacto;
    [ObservableProperty] private string? email;
    [ObservableProperty] private string? paginaWeb;
    [ObservableProperty] private bool cuentaCorriente = true;
    [ObservableProperty] private decimal? diasVencimiento;
    [ObservableProperty] private decimal? limiteCredito;
    [ObservableProperty] private decimal? bonificacion;
    [ObservableProperty] private string? claseComprobante;
    [ObservableProperty] private string? transporte;
    [ObservableProperty] private string? cbu;
    [ObservableProperty] private string? observaciones;

    protected override object Datos => new GuardarProveedorDto(Codigo, RazonSocial ?? "", NombreFantasia, Cuit, CondicionIva?.Valor ?? "", IngresosBrutos, Direccion, Localidad,
        Provincia, CodigoPostal, Telefono, Fax, Contacto, Email, PaginaWeb, CuentaCorriente, (int?)DiasVencimiento, LimiteCredito, Bonificacion ?? 0, ClaseComprobante,
        Transporte, Cbu, Observaciones);

    protected override bool HayElegido => Ficha is not null;

    protected override bool ElegidoActivo => Ficha is { Activo: true };

    private int TotalPaginas => Math.Max(1, (Total + TamanoPagina - 1) / TamanoPagina);

    public string TextoPagina => Total == 0 ? "Sin resultados" : $"{Total} proveedores · página {Pagina} de {TotalPaginas}";

    public override string TituloFicha => EsNuevo ? "Proveedor nuevo" : Ficha is { } f ? $"{f.Codigo} · {f.RazonSocial}" : "Ficha del proveedor";

    public override string TextoNuevo => "Nuevo proveedor";

    public override string AyudaBusqueda => BuscadorCuentaViewModel.AyudaConEnter;

    public string TextoAlta => Ficha is { } f && !EsNuevo ? $"Alta: {f.CreadoEn.ToLocalTime():dd/MM/yyyy}" : "";

    partial void OnSeleccionadoChanged(ProveedorResumenDto? value)
    {
        ultimo = value?.Id ?? ultimo;
        if (!Editando && !sinCargarFicha)
        {
            _ = CargarFichaAsync(value);
        }
    }

    protected override void Avisar()
    {
        base.Avisar();
        OnPropertyChanged(nameof(TextoAlta));
    }

    protected override void Filtrado() => _ = CargarPaginaAsync(1);

    /// <summary>Son muchos: se busca en el servidor, con Enter.</summary>
    protected override void Buscando()
    {
    }

    public async Task IniciarAsync()
    {
        foreach (var (tabla, lista) in new[] { ("ClaseComprobante", Clases), ("Transporte", Transportes) })
        {
            foreach (var item in (await api.ListarTablaAsync(tabla)).Valor ?? [])
            {
                lista.Add(item.Nombre);
            }
        }

        await CargarPaginaAsync(1);
    }

    protected override Task RecargarAsync() => CargarPaginaAsync(1);

    [RelayCommand(CanExecute = nameof(HayAnterior))]
    private Task AnteriorAsync() => CargarPaginaAsync(Pagina - 1);

    [RelayCommand(CanExecute = nameof(HaySiguiente))]
    private Task SiguienteAsync() => CargarPaginaAsync(Pagina + 1);

    private bool HayAnterior() => Pagina > 1;

    private bool HaySiguiente() => Pagina < TotalPaginas;

    protected override void Vaciar()
    {
        Seleccionado = null;
        Ficha = null;
        Restaurar();
    }

    protected override void VolverALaLista() => Seleccionado = Proveedores.FirstOrDefault(x => x.Id == ultimo) ?? Proveedores.FirstOrDefault();

    protected override async Task<Enviado> EnviarAsync()
    {
        var nuevo = EsNuevo;
        var r = await api.GuardarProveedorAsync(nuevo ? null : Ficha!.Id, (GuardarProveedorDto)Datos);
        return Enviado.De(r, Actualizar, nuevo ? $"Proveedor {r.Valor?.Codigo} creado." : "Proveedor guardado.");
    }

    protected override async Task<Enviado> CambiarActivoAsync(bool activo) =>
        Enviado.De(await api.CambiarActivoProveedorAsync(Ficha!.Id, activo), Actualizar, activo ? "Proveedor reactivado." : "Proveedor eliminado.");

    private async Task CargarPaginaAsync(int numero)
    {
        var esta = ++ultimaBusqueda;
        Error = null;
        var r = await api.ProveedoresAsync(new FiltroProveedoresDto(string.IsNullOrWhiteSpace(Busqueda) ? null : Busqueda.Trim(), MostrarInactivos ? true : null, numero, TamanoPagina));
        if (esta != ultimaBusqueda)
        {
            return;
        }

        if (!r.Correcto)
        {
            Error = r.Error;
            return;
        }

        Proveedores.Clear();
        foreach (var p in r.Valor!.Items)
        {
            Proveedores.Add(p);
        }

        Total = r.Valor.Total;
        Pagina = r.Valor.Pagina;
        Seleccionado = Proveedores.FirstOrDefault();
    }

    private async Task CargarFichaAsync(ProveedorResumenDto? resumen)
    {
        if (resumen is null)
        {
            Mostrar(null);
            return;
        }

        var r = await api.ProveedorAsync(resumen.Id);
        if (Seleccionado?.Id != resumen.Id || Editando)
        {
            return;
        }

        if (!r.Correcto)
        {
            Error = r.Error;
            return;
        }

        Mostrar(r.Valor);
    }

    /// <summary>Deja la ficha y su fila como quedaron guardadas.</summary>
    private void Actualizar(ProveedorDto p)
    {
        Mostrar(p);
        var d = p.Datos;
        var resumen = new ProveedorResumenDto(p.Id, p.Codigo, d.RazonSocial, d.Cuit, d.CondicionIva, d.Localidad, d.Telefono, d.Bonificacion, p.Activo, d.NombreFantasia);
        sinCargarFicha = true;
        if (Proveedores.FirstOrDefault(x => x.Id == p.Id) is { } fila)
        {
            Proveedores[Proveedores.IndexOf(fila)] = resumen;
        }
        else
        {
            Proveedores.Insert(0, resumen);
            Total++;
        }

        Seleccionado = resumen;
        sinCargarFicha = false;
    }

    private void Mostrar(ProveedorDto? proveedor) => Cargar(() =>
    {
        Ficha = proveedor;
        Restaurar();
    });

    protected override void Restaurar()
    {
        var d = Ficha?.Datos;
        Codigo = d?.Codigo;
        RazonSocial = d?.RazonSocial;
        NombreFantasia = d?.NombreFantasia;
        Cuit = ClientesViewModel.FormatoCuit(d?.Cuit);
        CondicionIva = Condiciones.FirstOrDefault(c => c.Valor == d?.CondicionIva) ?? Condiciones[0];
        IngresosBrutos = d?.IngresosBrutos;
        Direccion = d?.Direccion;
        Localidad = d?.Localidad;
        Provincia = d?.Provincia;
        CodigoPostal = d?.CodigoPostal;
        Telefono = d?.Telefono;
        Fax = d?.Fax;
        Contacto = d?.Contacto;
        Email = d?.Email;
        PaginaWeb = d?.PaginaWeb;
        CuentaCorriente = d?.CuentaCorriente ?? true;
        DiasVencimiento = d?.DiasVencimiento;
        LimiteCredito = d?.LimiteCredito;
        Bonificacion = d is null || d.Bonificacion == 0 ? null : d.Bonificacion;
        ClaseComprobante = d?.ClaseComprobante;
        Transporte = d?.Transporte;
        Cbu = d?.Cbu;
        Observaciones = d?.Observaciones;
    }
}
