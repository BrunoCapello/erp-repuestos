using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Data.Converters;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Clientes;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Domain.Clientes;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>
/// Pantalla de clientes: búsqueda y listado a la izquierda, ficha a la derecha (igual que Artículos).
/// La ficha muestra qué coeficiente le queda al cliente con su descuento y su recargo.
/// </summary>
public partial class ClientesViewModel(IApiClientes api, bool puedeEditar, IApiVentas? apiVentas = null)
    : PestanaViewModel(Titulos.Clientes, "Clientes.")
{
    public const int TamanoPagina = 50;

    public static IReadOnlyList<OpcionTexto> Condiciones { get; } =
    [
        new(nameof(Domain.Clientes.CondicionIva.ResponsableInscripto), "Responsable inscripto"),
        new(nameof(Domain.Clientes.CondicionIva.Monotributo), "Monotributo"),
        new(nameof(Domain.Clientes.CondicionIva.ConsumidorFinal), "Consumidor final"),
        new(nameof(Domain.Clientes.CondicionIva.Exento), "Exento"),
    ];

    public static IReadOnlyList<OpcionTexto> Listas { get; } =
        [new(nameof(ListaPrecio.Publico), "Pública"), new(nameof(ListaPrecio.Mecanicos), "Mecánicos"), new(nameof(ListaPrecio.Mayorista), "Mayorista")];

    /// <summary>Filtros con "Todas" como primera opción (valor vacío).</summary>
    public static IReadOnlyList<OpcionTexto> FiltroCondiciones { get; } = [new("", "Todas"), .. Condiciones];

    public static IReadOnlyList<OpcionTexto> FiltroListas { get; } = [new("", "Todas"), .. Listas];

    /// <summary>"Mayorista" → "Mayorista", "Publico" → "Pública" (para el listado).</summary>
    public static FuncValueConverter<string?, string?> TextoLista { get; } =
        new(v => Listas.FirstOrDefault(l => l.Valor == v)?.Texto ?? v);

    /// <summary>"20123456786" → "20-12345678-6".</summary>
    public static FuncValueConverter<string?, string?> TextoCuit { get; } = new(FormatoCuit);

    public static string NombreLista(string valor) => Listas.FirstOrDefault(l => l.Valor == valor)?.Texto ?? valor;

    public static string NombreCondicion(string valor) => Condiciones.FirstOrDefault(c => c.Valor == valor)?.Texto ?? valor;

    public static string? FormatoCuit(string? cuit) => cuit is { Length: 11 } n ? $"{n[..2]}-{n[2..10]}-{n[10]}" : cuit;

    public bool PuedeEditarClientes { get; } = puedeEditar;

    public ObservableCollection<ClienteResumenDto> Clientes { get; } = [];

    private int ultimaBusqueda;
    private bool sinCargarFicha;
    private bool cargado;

    [ObservableProperty] private string texto = "";
    [ObservableProperty] private OpcionTexto filtroCondicion = FiltroCondiciones[0];
    [ObservableProperty] private OpcionTexto filtroLista = FiltroListas[0];
    [ObservableProperty] private bool mostrarInactivos;

    public FiltroRango<string> FiltroCodigo { get; } = new();
    public FiltroCampo FiltroLocalidad { get; } = new();
    public FiltroCampo FiltroProvincia { get; } = new();

    [ObservableProperty] private OpcionTexto filtroZona = Todas;
    [ObservableProperty] private OpcionTexto filtroVendedor = Todos;

    private static readonly OpcionTexto Todas = new("", "Todas");
    private static readonly OpcionTexto Todos = new("", "Todos");

    public ObservableCollection<OpcionTexto> FiltroZonas { get; } = [Todas];
    public ObservableCollection<OpcionTexto> FiltroVendedores { get; } = [Todos];

    /// <summary>Las que ya se usaron: se ofrecen al escribir, así no quedan "Moron" y "Morón".</summary>
    public ObservableCollection<string> Localidades { get; } = [];
    public ObservableCollection<string> Provincias { get; } = [];

    public ObservableCollection<string> Zonas { get; } = [];
    public ObservableCollection<string> Transportes { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoPagina), nameof(TotalPaginas))]
    [NotifyCanExecuteChangedFor(nameof(AnteriorCommand), nameof(SiguienteCommand))]
    private int total;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoPagina))]
    [NotifyCanExecuteChangedFor(nameof(AnteriorCommand), nameof(SiguienteCommand))]
    private int pagina = 1;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(EditarCommand), nameof(DarDeBajaCommand), nameof(ReactivarCommand))]
    private ClienteResumenDto? seleccionado;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(EditarCommand), nameof(DarDeBajaCommand), nameof(ReactivarCommand))]
    [NotifyPropertyChangedFor(nameof(TituloFicha), nameof(TextoAlta))]
    private ClienteDto? ficha;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NuevoCommand), nameof(EditarCommand), nameof(GuardarCommand),
        nameof(CancelarCommand), nameof(DarDeBajaCommand), nameof(ReactivarCommand))]
    [NotifyPropertyChangedFor(nameof(SoloLectura), nameof(PuedeCambiarCodigo), nameof(TituloFicha))]
    private bool editando;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PuedeCambiarCodigo), nameof(TituloFicha), nameof(TextoAlta))]
    private bool esNuevo;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(BuscarCommand), nameof(GuardarCommand))]
    private bool ocupado;

    [ObservableProperty] private string? error;
    [ObservableProperty] private string? mensaje;

    // Campos de la ficha
    [ObservableProperty] private string codigo = "";
    [ObservableProperty] private string razonSocial = "";
    [ObservableProperty] private string nombreFantasia = "";
    [ObservableProperty] private string cuit = "";
    [ObservableProperty] private OpcionTexto condicionIva = Condiciones[2];
    [ObservableProperty] private string documento = "";
    [ObservableProperty] private string ingresosBrutos = "";
    [ObservableProperty] private string? zona;
    [ObservableProperty] private string? transporte;
    [ObservableProperty] private string direccion = "";
    [ObservableProperty] private string localidad = "";
    [ObservableProperty] private string provincia = "";
    [ObservableProperty] private string codigoPostal = "";
    [ObservableProperty] private string telefono = "";
    [ObservableProperty] private string email = "";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(TextoAjuste))] private OpcionTexto lista = Listas[0];
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(TextoAjuste))] private decimal? descuento;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(TextoAjuste))] private decimal? recargo;
    [ObservableProperty] private bool cuentaCorriente;
    [ObservableProperty] private decimal? limiteCredito;
    [ObservableProperty] private string observaciones = "";

    /// <summary>Vendedor del cliente: la factura lo propone al elegirlo.</summary>
    [ObservableProperty] private VendedorDto? vendedor;

    public ObservableCollection<VendedorDto> Vendedores { get; } = [];

    public bool SoloLectura => !Editando;

    public bool PuedeCambiarCodigo => Editando && EsNuevo;

    public int TotalPaginas => Math.Max(1, (Total + TamanoPagina - 1) / TamanoPagina);

    public string TextoPagina => Total == 0 ? "Sin resultados" : $"{Total} clientes · página {Pagina} de {TotalPaginas}";

    public string TituloFicha => EsNuevo && Editando
        ? "Cliente nuevo"
        : Ficha is { } f ? $"{f.Codigo} · {f.RazonSocial}" : "";

    public string TextoAlta => Ficha is { CreadoEn: var c } && c != default && !EsNuevo
        ? $"Alta: {c.ToLocalTime():dd/MM/yyyy}  ·  Última compra: {(Ficha.UltimaCompra is { } u ? u.ToString("dd/MM/yyyy") : "ninguna")}"
        : "";

    /// <summary>Cómo le queda el precio: "Lista mayorista −15 % +3 % = 87,55 % del precio de lista".</summary>
    public string TextoAjuste
    {
        get
        {
            var coeficiente = new Cliente { RazonSocial = "", Descuento = Descuento ?? 0, Recargo = Recargo ?? 0 }.Coeficiente;
            var nombre = Lista.Texto.ToLowerInvariant();
            return coeficiente == 1
                ? $"Paga el precio de la lista {nombre}, sin ajuste."
                : $"Paga el {(coeficiente * 100).ToString("0.##", CultureInfo.CurrentCulture)} % del precio de la lista {nombre}.";
        }
    }

    partial void OnSeleccionadoChanged(ClienteResumenDto? value)
    {
        if (!Editando && !sinCargarFicha)
        {
            _ = CargarFichaAsync(value);
        }
    }

    partial void OnFiltroCondicionChanged(OpcionTexto value) => BuscarSiCargado();

    partial void OnFiltroListaChanged(OpcionTexto value) => BuscarSiCargado();

    partial void OnFiltroZonaChanged(OpcionTexto value) => BuscarSiCargado();

    partial void OnFiltroVendedorChanged(OpcionTexto value) => BuscarSiCargado();

    partial void OnMostrarInactivosChanged(bool value) => BuscarSiCargado();

    [RelayCommand]
    private async Task LimpiarFiltrosAsync()
    {
        cargado = false; // que cada filtro que se vacía no busque por su cuenta
        Texto = "";
        FiltroCodigo.Todos = true;
        FiltroLocalidad.Todos = true;
        FiltroProvincia.Todos = true;
        FiltroCondicion = FiltroCondiciones[0];
        FiltroLista = FiltroListas[0];
        FiltroZona = Todas;
        FiltroVendedor = Todos;
        MostrarInactivos = false;
        cargado = true;
        await CargarPaginaAsync(1);
    }

    public async Task IniciarAsync()
    {
        cargado = true;
        if (apiVentas is not null && await apiVentas.VendedoresAsync() is { Correcto: true } vendedores)
        {
            foreach (var v in vendedores.Valor!)
            {
                Vendedores.Add(v);
                FiltroVendedores.Add(new OpcionTexto(v.Usuario, v.Nombre));
            }
        }

        if (apiVentas is not null)
        {
            foreach (var z in (await apiVentas.ListarTablaAsync("Zona")).Valor ?? [])
            {
                Zonas.Add(z.Nombre);
                FiltroZonas.Add(new OpcionTexto(z.Nombre, z.Nombre));
            }

            foreach (var t in (await apiVentas.ListarTablaAsync("Transporte")).Valor ?? [])
            {
                Transportes.Add(t.Nombre);
            }
        }

        await CargarLugaresAsync();

        await CargarPaginaAsync(1);
    }

    private async Task CargarLugaresAsync()
    {
        if (await api.LugaresClientesAsync() is { Correcto: true, Valor: { } lugares })
        {
            Cargar(Localidades, lugares.Localidades);
            Cargar(Provincias, lugares.Provincias);
        }

        static void Cargar(ObservableCollection<string> lista, IReadOnlyList<string> valores)
        {
            if (lista.SequenceEqual(valores))
            {
                return;
            }

            lista.Clear();
            foreach (var v in valores)
            {
                lista.Add(v);
            }
        }
    }

    [RelayCommand(CanExecute = nameof(NoOcupado))]
    private Task BuscarAsync() => CargarPaginaAsync(1);

    private bool NoOcupado() => !Ocupado;

    [RelayCommand(CanExecute = nameof(HayAnterior))]
    private Task AnteriorAsync() => CargarPaginaAsync(Pagina - 1);

    [RelayCommand(CanExecute = nameof(HaySiguiente))]
    private Task SiguienteAsync() => CargarPaginaAsync(Pagina + 1);

    private bool HayAnterior() => Pagina > 1;

    private bool HaySiguiente() => Pagina < TotalPaginas;

    [RelayCommand(CanExecute = nameof(PuedeNuevo))]
    private void Nuevo()
    {
        Seleccionado = null;
        Ficha = null;
        MostrarEnFicha(null);
        EsNuevo = true;
        Limpiar();
        Editando = true;
    }

    private bool PuedeNuevo() => PuedeEditarClientes && !Editando;

    [RelayCommand(CanExecute = nameof(PuedeEditar))]
    private void Editar()
    {
        Limpiar();
        EsNuevo = false;
        Editando = true;
    }

    private bool PuedeEditar() => PuedeEditarClientes && !Editando && Ficha is not null;

    [RelayCommand(CanExecute = nameof(PuedeGuardar))]
    private async Task GuardarAsync()
    {
        Limpiar();
        var codigoPedido = EsNuevo && Codigo.Trim().Length > 0 ? Codigo.Trim() : null;
        if (codigoPedido is not null && !codigoPedido.All(char.IsAsciiDigit))
        {
            Error = "El código tiene que ser un número (o dejalo vacío para que se asigne solo).";
            return;
        }

        var datos = new GuardarClienteDto(
            EsNuevo ? codigoPedido : Ficha?.Codigo,
            RazonSocial,
            NombreFantasia,
            Cuit,
            CondicionIva.Valor,
            Direccion,
            Localidad,
            Provincia,
            CodigoPostal,
            Telefono,
            Email,
            Lista.Valor,
            Descuento ?? 0,
            Recargo ?? 0,
            CuentaCorriente,
            LimiteCredito,
            Observaciones,
            Vendedor?.Usuario,
            Documento,
            IngresosBrutos,
            Zona,
            Transporte);

        Ocupado = true;
        try
        {
            var nuevo = EsNuevo;
            var resultado = nuevo ? await api.CrearClienteAsync(datos) : await api.EditarClienteAsync(Ficha!.Id, datos);
            if (!resultado.Correcto)
            {
                Error = resultado.Error;
                return;
            }

            Editando = false;
            EsNuevo = false;
            Ficha = resultado.Valor;
            MostrarEnFicha(Ficha);
            ReemplazarEnLista(resultado.Valor!);
            Mensaje = nuevo ? $"Cliente {resultado.Valor!.Codigo} creado." : "Cliente guardado.";
            await CargarLugaresAsync();
        }
        finally
        {
            Ocupado = false;
        }
    }

    private bool PuedeGuardar() => Editando && !Ocupado;

    [RelayCommand(CanExecute = nameof(EstaEditando))]
    private void Cancelar()
    {
        Editando = false;
        EsNuevo = false;
        Limpiar();
        MostrarEnFicha(Ficha);
    }

    private bool EstaEditando() => Editando;

    [RelayCommand(CanExecute = nameof(PuedeDarDeBaja))]
    private Task DarDeBajaAsync() => CambiarActivoAsync(false, "Cliente dado de baja.");

    private bool PuedeDarDeBaja() => PuedeEditarClientes && !Editando && Ficha is { Activo: true };

    [RelayCommand(CanExecute = nameof(PuedeReactivar))]
    private Task ReactivarAsync() => CambiarActivoAsync(true, "Cliente reactivado.");

    private bool PuedeReactivar() => PuedeEditarClientes && !Editando && Ficha is { Activo: false };

    private async Task CambiarActivoAsync(bool activo, string mensajeOk)
    {
        Limpiar();
        var resultado = await api.CambiarActivoClienteAsync(Ficha!.Id, activo);
        if (!resultado.Correcto)
        {
            Error = resultado.Error;
            return;
        }

        Ficha = resultado.Valor;
        ReemplazarEnLista(resultado.Valor!);
        Mensaje = mensajeOk;
    }

    private void Limpiar()
    {
        Error = null;
        Mensaje = null;
    }

    private void BuscarSiCargado()
    {
        if (cargado && !Ocupado)
        {
            _ = CargarPaginaAsync(1);
        }
    }

    private async Task CargarPaginaAsync(int numero)
    {
        var esta = Interlocked.Increment(ref ultimaBusqueda);
        if (!LeerCodigo(FiltroCodigo.Desde, out var desde) || !LeerCodigo(FiltroCodigo.Hasta, out var hasta))
        {
            Error = "Los códigos desde y hasta tienen que ser números.";
            return;
        }

        Ocupado = true;
        Error = null;
        try
        {
            var filtro = new FiltroClientesDto(
                Texto: string.IsNullOrWhiteSpace(Texto) ? null : Texto.Trim(),
                CondicionIva: FiltroCondicion.Valor.Length == 0 ? null : FiltroCondicion.Valor,
                Lista: FiltroLista.Valor.Length == 0 ? null : FiltroLista.Valor,
                CodigoDesde: desde,
                CodigoHasta: hasta,
                Localidad: FiltroLocalidad.Valor,
                Provincia: FiltroProvincia.Valor,
                Zona: FiltroZona.Valor.Length == 0 ? null : FiltroZona.Valor,
                Vendedor: FiltroVendedor.Valor.Length == 0 ? null : FiltroVendedor.Valor,
                Inactivos: MostrarInactivos ? true : null,
                Pagina: numero,
                Tamano: TamanoPagina);
            var resultado = await api.BuscarClientesAsync(filtro);
            if (esta != Volatile.Read(ref ultimaBusqueda))
            {
                return;
            }

            if (!resultado.Correcto)
            {
                Error = resultado.Error;
                return;
            }

            Clientes.Clear();
            foreach (var c in resultado.Valor!.Items)
            {
                Clientes.Add(c);
            }

            Total = resultado.Valor.Total;
            Pagina = resultado.Valor.Pagina;
            Seleccionado = Clientes.FirstOrDefault();
        }
        finally
        {
            if (esta == Volatile.Read(ref ultimaBusqueda))
            {
                Ocupado = false;
            }
        }
    }

    private static bool LeerCodigo(string? texto, out int? codigo)
    {
        codigo = int.TryParse(texto?.Trim(), out var n) ? n : null;
        return codigo is not null || string.IsNullOrWhiteSpace(texto);
    }

    private async Task CargarFichaAsync(ClienteResumenDto? resumen)
    {
        if (resumen is null)
        {
            Ficha = null;
            MostrarEnFicha(null);
            return;
        }

        var resultado = await api.ObtenerClienteAsync(resumen.Id);
        if (resultado.Correcto && Seleccionado?.Id == resumen.Id)
        {
            Ficha = resultado.Valor;
            MostrarEnFicha(Ficha);
        }
        else if (!resultado.Correcto)
        {
            Error = resultado.Error;
        }
    }

    private void ReemplazarEnLista(ClienteDto c)
    {
        var resumen = new ClienteResumenDto(c.Id, c.Codigo, c.RazonSocial, c.Cuit, c.CondicionIva, c.Localidad, c.Telefono,
            c.Lista, c.Descuento, c.Recargo, c.Activo, c.Direccion, c.Zona);

        // Al cambiar la fila, el listado se queda un instante sin selección: no hay que vaciar la ficha ni volver a pedirla.
        sinCargarFicha = true;
        var existente = Clientes.FirstOrDefault(x => x.Id == c.Id);
        if (existente is null)
        {
            Clientes.Insert(0, resumen);
            Total++;
        }
        else
        {
            Clientes[Clientes.IndexOf(existente)] = resumen;
        }

        Seleccionado = resumen;
        sinCargarFicha = false;
    }

    private void MostrarEnFicha(ClienteDto? c)
    {
        Codigo = c?.Codigo ?? "";
        RazonSocial = c?.RazonSocial ?? "";
        NombreFantasia = c?.NombreFantasia ?? "";
        Cuit = FormatoCuit(c?.Cuit) ?? "";
        CondicionIva = Condiciones.FirstOrDefault(x => x.Valor == c?.CondicionIva) ?? Condiciones[2];
        Documento = c?.Documento ?? "";
        IngresosBrutos = c?.IngresosBrutos ?? "";
        Zona = Elegir(Zonas, c?.Zona);
        Transporte = Elegir(Transportes, c?.Transporte);
        Direccion = c?.Direccion ?? "";
        Localidad = c?.Localidad ?? "";
        Provincia = c?.Provincia ?? "";
        CodigoPostal = c?.CodigoPostal ?? "";
        Telefono = c?.Telefono ?? "";
        Email = c?.Email ?? "";
        Lista = Listas.FirstOrDefault(x => x.Valor == c?.Lista) ?? Listas[0];
        Descuento = c is null || c.Descuento == 0 ? null : c.Descuento;
        Recargo = c is null || c.Recargo == 0 ? null : c.Recargo;
        CuentaCorriente = c?.CuentaCorriente ?? false;
        LimiteCredito = c?.LimiteCredito;
        Observaciones = c?.Observaciones ?? "";
        Vendedor = Vendedores.FirstOrDefault(v => v.Usuario.Equals(c?.Vendedor, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>La opción guardada; si después se dio de baja de la tabla, se agrega para no perderla al guardar.</summary>
    private static string? Elegir(ObservableCollection<string> opciones, string? valor)
    {
        if (valor is not null && !opciones.Contains(valor))
        {
            opciones.Add(valor);
        }

        return valor;
    }
}
