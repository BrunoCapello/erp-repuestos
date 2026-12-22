using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Compras;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Maestro de proveedores: listado a la izquierda y ficha a la derecha, igual que Clientes.</summary>
public partial class ProveedoresViewModel(IApiCompras api) : PestanaViewModel(Titulos.Proveedores, "")
{
    public const int TamanoPagina = 50;

    private int ultimaBusqueda;
    private bool sinCargarFicha;

    public static IReadOnlyList<OpcionTexto> Condiciones => ClientesViewModel.Condiciones;

    public ObservableCollection<ProveedorResumenDto> Proveedores { get; } = [];

    public ObservableCollection<string> Clases { get; } = [];

    public ObservableCollection<string> Transportes { get; } = [];

    [ObservableProperty] private string texto = "";
    [ObservableProperty] private bool mostrarInactivos;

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
    [NotifyCanExecuteChangedFor(nameof(EditarCommand), nameof(DarDeBajaCommand), nameof(ReactivarCommand))]
    [NotifyPropertyChangedFor(nameof(TituloFicha), nameof(TextoAlta))]
    private ProveedorDto? ficha;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NuevoCommand), nameof(EditarCommand), nameof(GuardarCommand), nameof(CancelarCommand), nameof(DarDeBajaCommand), nameof(ReactivarCommand))]
    [NotifyPropertyChangedFor(nameof(SoloLectura), nameof(PuedeCambiarCodigo), nameof(TituloFicha))]
    private bool editando;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PuedeCambiarCodigo), nameof(TituloFicha), nameof(TextoAlta))]
    private bool esNuevo;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GuardarCommand))]
    private bool ocupado;

    [ObservableProperty] private string? error;
    [ObservableProperty] private string? mensaje;

    // Campos de la ficha
    [ObservableProperty] private string? codigo;
    [ObservableProperty] private string? razonSocial;
    [ObservableProperty] private string? nombreFantasia;
    [ObservableProperty] private string? cuit;
    [ObservableProperty] private OpcionTexto condicionIva = Condiciones[0];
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

    public bool SoloLectura => !Editando;

    public bool PuedeCambiarCodigo => Editando && EsNuevo;

    private int TotalPaginas => Math.Max(1, (Total + TamanoPagina - 1) / TamanoPagina);

    public string TextoPagina => Total == 0 ? "Sin resultados" : $"{Total} proveedores · página {Pagina} de {TotalPaginas}";

    public string TituloFicha => EsNuevo && Editando ? "Proveedor nuevo" : Ficha is { } f ? $"{f.Codigo} · {f.RazonSocial}" : "";

    public string TextoAlta => Ficha is { } f && !EsNuevo ? $"Alta: {f.CreadoEn.ToLocalTime():dd/MM/yyyy}" : "";

    partial void OnSeleccionadoChanged(ProveedorResumenDto? value)
    {
        if (!Editando && !sinCargarFicha)
        {
            _ = CargarFichaAsync(value);
        }
    }

    partial void OnMostrarInactivosChanged(bool value) => _ = CargarPaginaAsync(1);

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

    [RelayCommand]
    private Task BuscarAsync() => CargarPaginaAsync(1);

    [RelayCommand(CanExecute = nameof(HayAnterior))]
    private Task AnteriorAsync() => CargarPaginaAsync(Pagina - 1);

    [RelayCommand(CanExecute = nameof(HaySiguiente))]
    private Task SiguienteAsync() => CargarPaginaAsync(Pagina + 1);

    private bool HayAnterior() => Pagina > 1;

    private bool HaySiguiente() => Pagina < TotalPaginas;

    [RelayCommand(CanExecute = nameof(SoloLectura))]
    private void Nuevo()
    {
        Seleccionado = null;
        Ficha = null;
        Mostrar(null);
        EsNuevo = true;
        Limpiar();
        Editando = true;
    }

    [RelayCommand(CanExecute = nameof(PuedeEditar))]
    private void Editar()
    {
        Limpiar();
        EsNuevo = false;
        Editando = true;
    }

    private bool PuedeEditar() => !Editando && Ficha is not null;

    [RelayCommand(CanExecute = nameof(PuedeGuardar))]
    private async Task GuardarAsync()
    {
        Limpiar();
        Ocupado = true;
        try
        {
            var nuevo = EsNuevo;
            var datos = new GuardarProveedorDto(Codigo, RazonSocial ?? "", NombreFantasia, Cuit, CondicionIva.Valor, IngresosBrutos, Direccion, Localidad, Provincia,
                CodigoPostal, Telefono, Fax, Contacto, Email, PaginaWeb, CuentaCorriente, (int?)DiasVencimiento, LimiteCredito, Bonificacion ?? 0, ClaseComprobante,
                Transporte, Cbu, Observaciones);
            var r = await api.GuardarProveedorAsync(nuevo ? null : Ficha!.Id, datos);
            if (!r.Correcto)
            {
                Error = r.Error;
                return;
            }

            Editando = false;
            EsNuevo = false;
            Actualizar(r.Valor!);
            Mensaje = nuevo ? $"Proveedor {r.Valor!.Codigo} creado." : "Proveedor guardado.";
        }
        finally
        {
            Ocupado = false;
        }
    }

    private bool PuedeGuardar() => Editando && !Ocupado;

    [RelayCommand(CanExecute = nameof(Editando))]
    private void Cancelar()
    {
        Editando = false;
        EsNuevo = false;
        Limpiar();
        Mostrar(Ficha);
    }

    [RelayCommand(CanExecute = nameof(PuedeDarDeBaja))]
    private Task DarDeBajaAsync() => CambiarActivoAsync(false, "Proveedor dado de baja.");

    private bool PuedeDarDeBaja() => PuedeEditar() && Ficha!.Activo;

    [RelayCommand(CanExecute = nameof(PuedeReactivar))]
    private Task ReactivarAsync() => CambiarActivoAsync(true, "Proveedor reactivado.");

    private bool PuedeReactivar() => PuedeEditar() && !Ficha!.Activo;

    private async Task CambiarActivoAsync(bool activo, string listo)
    {
        Limpiar();
        var r = await api.CambiarActivoProveedorAsync(Ficha!.Id, activo);
        if (!r.Correcto)
        {
            Error = r.Error;
            return;
        }

        Actualizar(r.Valor!);
        Mensaje = listo;
    }

    private void Limpiar() => (Error, Mensaje) = (null, null);

    private async Task CargarPaginaAsync(int numero)
    {
        var esta = ++ultimaBusqueda;
        Error = null;
        var r = await api.ProveedoresAsync(new FiltroProveedoresDto(string.IsNullOrWhiteSpace(Texto) ? null : Texto.Trim(), MostrarInactivos ? true : null, numero, TamanoPagina));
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
            Ficha = null;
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

        Ficha = r.Valor;
        Mostrar(Ficha);
    }

    /// <summary>Deja la ficha y su fila como quedaron guardadas.</summary>
    private void Actualizar(ProveedorDto p)
    {
        Ficha = p;
        Mostrar(p);
        var d = p.Datos;
        var resumen = new ProveedorResumenDto(p.Id, p.Codigo, d.RazonSocial, d.Cuit, d.CondicionIva, d.Localidad, d.Telefono, d.Bonificacion, p.Activo);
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

    private void Mostrar(ProveedorDto? proveedor)
    {
        var d = proveedor?.Datos;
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
