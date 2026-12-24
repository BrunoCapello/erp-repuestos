using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Domain.Articulos;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Opción de un combo con "ninguno/todos" como primera opción (Id null).</summary>
public sealed record Opcion(Guid? Id, string Nombre)
{
    public override string ToString() => Nombre;
}

/// <summary>Opción de texto fijo (moneda, alícuota de IVA): el valor que viaja a la API y el texto que se muestra.</summary>
public sealed record OpcionTexto(string Valor, string Texto)
{
    public override string ToString() => Texto;
}

/// <summary>
/// Pantalla de artículos: búsqueda con filtros y listado a la izquierda, ficha a la derecha.
/// El precio de la ficha se recalcula mientras se escribe el costo o el margen.
/// Los datos, la ubicación y los precios son permisos distintos: lo que el usuario no puede cambiar se ve, pero bloqueado.
/// </summary>
/// <param name="veCostos">Sin esto se ven los precios de venta, pero no el costo, los porcentajes ni los precios de compra.</param>
public partial class ArticulosViewModel(IApiArticulos api, bool puedeDatos, bool puedeUbicacion, bool puedePrecios, bool veCostos)
    : AbmViewModel(Titulos.Articulos, "Artículos.", puedeDatos || puedeUbicacion || puedePrecios)
{
    public const int TamanoPagina = 50;

    public static IReadOnlyList<OpcionTexto> Monedas { get; } =
        [new(nameof(Moneda.Pesos), "Pesos"), new(nameof(Moneda.Dolares), "Dólares")];

    public static IReadOnlyList<OpcionTexto> Alicuotas { get; } =
        [new(nameof(Domain.Articulos.AlicuotaIva.General), "21 %"), new(nameof(Domain.Articulos.AlicuotaIva.Reducida), "10,5 %"), new(nameof(Domain.Articulos.AlicuotaIva.Exento), "Exento")];

    public static IReadOnlyList<OpcionTexto> Listas { get; } =
        [new(nameof(ListaPrecio.Publico), "Consumidor final / minorista"), new(nameof(ListaPrecio.Mecanicos), "Mecánicos"), new(nameof(ListaPrecio.Mayorista), "Mayorista")];

    /// <summary>Las tres listas: los que se trabajan, los que no, y todos juntos con los inactivos en otro color.</summary>
    public static IReadOnlyList<OpcionTexto> Listados { get; } =
        [new("Activos", "Activos"), new("Inactivos", "Inactivos"), new("Todos", "Activos e inactivos")];

    public override string PreguntaEliminar => $"¿Inactivar {TituloFicha}? No sale más al vender ni en los pedidos.";

    public override string TextoEliminar => "Inactivar";

    public override string TextoConfirmar => "Sí";

    public override bool EnfocaConfirmar => true;

    public override bool PuedeCrear => puedeDatos;

    public bool VeCostos => veCostos;

    public bool HabilitaDatos => Habilitada && puedeDatos;

    public bool BloqueaDatos => !HabilitaDatos;

    public bool HabilitaUbicacion => Habilitada && puedeUbicacion;

    public bool HabilitaPrecios => Habilitada && puedePrecios;

    public bool BloqueaPrecios => !HabilitaPrecios;

    /// <summary>"Solo podés cambiar la ubicación", para que se entienda por qué el resto está bloqueado.</summary>
    public string TextoPermisos
    {
        get
        {
            (bool Puede, string Que)[] partes = [(puedeDatos, "los datos"), (puedeUbicacion, "la ubicación"), (puedePrecios, "los precios")];
            return !PuedeEditar || partes.All(p => p.Puede) ? "" : $"Tu rol permite cambiar solo {string.Join(" y ", partes.Where(p => p.Puede).Select(p => p.Que))}.";
        }
    }

    /// <summary>Lista cuyos precios se muestran en el listado y en la ficha.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EsMayorista), nameof(EsMecanicos), nameof(EsPublico), nameof(TextoDescuentoMaximo))]
    private OpcionTexto lista = Listas[0];

    public bool EsMayorista => Lista.Valor == nameof(ListaPrecio.Mayorista);

    public bool EsMecanicos => Lista.Valor == nameof(ListaPrecio.Mecanicos);

    public bool EsPublico => Lista.Valor == nameof(ListaPrecio.Publico);

    /// <summary>Título del tope de descuento: dice a qué lista corresponde.</summary>
    public string TextoDescuentoMaximo => $"Desc. máximo {(EsPublico ? "Público" : Lista.Texto)} %";

    public ObservableCollection<ArticuloResumenDto> Articulos { get; } = [];

    // Filtros: cada uno con su "Todos" al lado, como en el sistema anterior.
    /// <summary>La barra: código, código de origen o descripción.</summary>
    public FiltroCampo FiltroTexto { get; } = new();
    public FiltroRango<string> FiltroCodigo { get; } = new();
    public FiltroCampo FiltroCodigoBarras { get; } = new();
    public FiltroLista FiltroMarca { get; } = new("marca");
    public FiltroLista FiltroRubro { get; } = new("rubro");
    public FiltroLista FiltroFamilia { get; } = new("familia");
    public FiltroProveedor FiltroProveedor { get; } = new();
    public FiltroRango<DateTime?> FiltroAlta { get; } = new();

    // Combos de la ficha ("Ninguno")
    public ObservableCollection<Opcion> Rubros { get; } = [];
    public ObservableCollection<Opcion> Familias { get; } = [];
    public ObservableCollection<Opcion> Marcas { get; } = [];

    [ObservableProperty]
    private OpcionTexto listado = Listados[0];

    [ObservableProperty]
    private bool soloWeb;

    [ObservableProperty]
    private bool soloDestacados;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoPagina), nameof(TotalPaginas))]
    [NotifyCanExecuteChangedFor(nameof(AnteriorCommand), nameof(SiguienteCommand))]
    private int total;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoPagina))]
    [NotifyCanExecuteChangedFor(nameof(AnteriorCommand), nameof(SiguienteCommand))]
    private int pagina = 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoCotizacion), nameof(TextoCostoEnPesos))]
    private CotizacionDto? cotizacion;

    /// <summary>Tramos de la tabla de precios, para calcular la vista previa igual que el servidor.</summary>
    private IReadOnlyList<TramoPrecio> tramos = [];

    [ObservableProperty]
    private ArticuloResumenDto? seleccionado;

    /// <summary>La ficha completa del artículo seleccionado.</summary>
    [ObservableProperty]
    private ArticuloDto? ficha;

    // Campos de la ficha
    [ObservableProperty] private string codigo = "";
    [ObservableProperty] private string descripcion = "";
    [ObservableProperty] private Opcion? rubro;
    [ObservableProperty] private Opcion? familia;
    [ObservableProperty] private Opcion? marca;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(PublicoNeto), nameof(PublicoFinal), nameof(MayoristaNeto), nameof(MayoristaFinal), nameof(MecanicosNeto), nameof(MecanicosFinal), nameof(TextoMargenPublico), nameof(TextoMargenMayorista), nameof(TextoMargenMecanicos), nameof(AvisoSinCotizacion), nameof(TextoCostoEnPesos))] private OpcionTexto monedaCosto = Monedas[0];
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(PublicoNeto), nameof(PublicoFinal), nameof(MayoristaNeto), nameof(MayoristaFinal), nameof(MecanicosNeto), nameof(MecanicosFinal), nameof(TextoMargenPublico), nameof(TextoMargenMayorista), nameof(TextoMargenMecanicos), nameof(TextoCostoEnPesos))] private decimal? costo;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(PublicoNeto), nameof(PublicoFinal), nameof(MayoristaNeto), nameof(MayoristaFinal), nameof(MecanicosNeto), nameof(MecanicosFinal), nameof(TextoMargenPublico), nameof(TextoMargenMayorista), nameof(TextoMargenMecanicos))] private decimal? margenPublico;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(PublicoNeto), nameof(PublicoFinal), nameof(MayoristaNeto), nameof(MayoristaFinal), nameof(MecanicosNeto), nameof(MecanicosFinal), nameof(TextoMargenPublico), nameof(TextoMargenMayorista), nameof(TextoMargenMecanicos))] private decimal? margenMayorista;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(MecanicosNeto), nameof(MecanicosFinal), nameof(TextoMargenMecanicos))] private decimal? margenMecanicos;
    [ObservableProperty] private decimal? descuentoMaximoPublico;
    [ObservableProperty] private decimal? descuentoMaximoMayorista;
    [ObservableProperty] private decimal? descuentoMaximoMecanicos;
    [ObservableProperty] private string textoCostoPromedio = "";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(PublicoFinal), nameof(MayoristaFinal), nameof(MecanicosFinal))] private OpcionTexto alicuotaIva = Alicuotas[0];
    [ObservableProperty] private string codigoBarras = "";
    [ObservableProperty] private string codigosAlternativos = "";
    [ObservableProperty] private string aplicaciones = "";
    [ObservableProperty] private decimal? stockMinimo;
    [ObservableProperty] private decimal? impuestoInterno;
    [ObservableProperty] private decimal? stockOptimo;
    [ObservableProperty] private decimal? stockMaximo;
    [ObservableProperty] private int? garantiaMeses;
    [ObservableProperty] private string observaciones = "";
    [ObservableProperty] private bool permiteStockNegativo = true;
    [ObservableProperty] private bool publicarWeb;
    [ObservableProperty] private bool destacadoWeb;
    [ObservableProperty] private string descripcionWeb = "";
    [ObservableProperty] private string posicionArancelaria = "";

    /// <summary>La foto es opcional. Se guarda junto con la ficha.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TieneFoto))]
    [NotifyCanExecuteChangedFor(nameof(QuitarFotoCommand))]
    private byte[]? foto;

    public bool TieneFoto => Foto is not null;

    private bool fotoCambiada;

    /// <summary>De qué artículo es la foto que está en la ficha.</summary>
    private Guid? fotoDe;

    private async Task MostrarFotoAsync(ArticuloDto? a)
    {
        var id = a is { TieneFoto: true } ? a.Id : (Guid?)null;
        if (id == fotoDe && !fotoCambiada)
        {
            return;
        }

        fotoCambiada = false;
        fotoDe = id;
        Foto = null;
        if (id is { } pedida && (await api.FotoArticuloAsync(pedida)).Valor?.Datos is { } datos && fotoDe == pedida && !fotoCambiada)
        {
            Foto = datos;
        }
    }

    /// <summary>Los de la ficha, primero el del último ingreso.</summary>
    public ObservableCollection<RenglonProveedor> Proveedores { get; } = [];

    [ObservableProperty] private string? ubicacion;

    /// <summary>Ubicaciones que ya usa algún artículo, para elegir en la solapa Stock.</summary>
    public ObservableCollection<string> Ubicaciones { get; } = [];

    private bool cargado;
    private bool escuchando;
    private bool sinCargarFicha;

    /// <summary>Número de la última búsqueda pedida: si llega la respuesta de una anterior, se descarta.</summary>
    private int ultimaBusqueda;
    private Guid? ultimo;

    protected override bool HayElegido => Ficha is not null;

    protected override bool ElegidoActivo => Ficha is { Activo: true };

    public override string TextoNuevo => "Nuevo artículo";

    /// <summary>Tiene su propia barra, con todos los filtros.</summary>
    public override bool BuscaArriba => false;

    protected override void Avisar()
    {
        base.Avisar();
        foreach (var nombre in new[] { nameof(HabilitaDatos), nameof(BloqueaDatos), nameof(HabilitaUbicacion), nameof(HabilitaPrecios), nameof(BloqueaPrecios), nameof(TextoAlta), nameof(TextoCostoModificado) })
        {
            OnPropertyChanged(nombre);
        }

        if (!veCostos)
        {
            // Los precios salen de la ficha y no de una cuenta: cambian con ella.
            foreach (var nombre in new[] { nameof(PublicoNeto), nameof(PublicoFinal), nameof(MayoristaNeto), nameof(MayoristaFinal), nameof(MecanicosNeto), nameof(MecanicosFinal) })
            {
                OnPropertyChanged(nombre);
            }
        }

        AgregarProveedorCommand.NotifyCanExecuteChanged();
        QuitarProveedorCommand.NotifyCanExecuteChanged();
        QuitarFotoCommand.NotifyCanExecuteChanged();
    }

    public int TotalPaginas => Math.Max(1, (Total + TamanoPagina - 1) / TamanoPagina);

    public string TextoPagina => Total == 0 ? "Sin resultados" : $"Página {Pagina} de {TotalPaginas} · {Total} artículos";

    public string TextoCotizacion => Cotizacion is { } c
        ? $"Dólar: {c.Valor:C2} (desde el {c.Fecha.LocalDateTime:dd/MM/yyyy})"
        : "Dólar: sin cargar";

    /// <summary>Título de la ficha: "3054 · Pastillas de freno" o "Artículo nuevo".</summary>
    public override string TituloFicha => EsNuevo ? "Artículo nuevo" : Ficha is { } f ? $"{f.Codigo} · {f.Descripcion}" : "Ficha del artículo";

    public string TextoAlta => Ficha is { CreadoEn: var c } && c != default && !EsNuevo
        ? $"Alta: {c.ToLocalTime():dd/MM/yyyy}"
        : "";

    public string TextoCostoModificado => Ficha?.CostoModificadoEn is { } c && !EsNuevo
        ? $"Último cambio de costo: {c.ToLocalTime():dd/MM/yyyy HH:mm}"
        : "";

    /// <summary>Costo convertido con el dólar vigente (solo si el costo está en dólares).</summary>
    public string TextoCostoEnPesos => MonedaCosto.Valor == nameof(Moneda.Dolares) && Cotizacion is not null
        ? $"Costo en pesos: {Tabla().CostoEnPesos(ArticuloDeLaFicha()):C2}"
        : "";

    public bool AvisoSinCotizacion => MonedaCosto.Valor == nameof(Moneda.Dolares) && Cotizacion is null;

    /// <summary>Los que mandó el servidor, para quien no ve los costos y no puede hacer la cuenta acá.</summary>
    private PreciosDto? PreciosDeLaFicha => EsNuevo ? null : Ficha?.Precios;

    // Vista previa con los valores que se están escribiendo (misma cuenta que el servidor).
    public decimal PublicoNeto => veCostos ? Tabla().PrecioNeto(ArticuloDeLaFicha(), ListaPrecio.Publico) : PreciosDeLaFicha?.PublicoNeto ?? 0;

    public decimal PublicoFinal => veCostos ? Tabla().PrecioFinal(ArticuloDeLaFicha(), ListaPrecio.Publico) : PreciosDeLaFicha?.PublicoFinal ?? 0;

    public decimal MayoristaNeto => veCostos ? Tabla().PrecioNeto(ArticuloDeLaFicha(), ListaPrecio.Mayorista) : PreciosDeLaFicha?.MayoristaNeto ?? 0;

    public decimal MayoristaFinal => veCostos ? Tabla().PrecioFinal(ArticuloDeLaFicha(), ListaPrecio.Mayorista) : PreciosDeLaFicha?.MayoristaFinal ?? 0;

    public decimal MecanicosNeto => veCostos ? Tabla().PrecioNeto(ArticuloDeLaFicha(), ListaPrecio.Mecanicos) : PreciosDeLaFicha?.MecanicosNeto ?? 0;

    public decimal MecanicosFinal => veCostos ? Tabla().PrecioFinal(ArticuloDeLaFicha(), ListaPrecio.Mecanicos) : PreciosDeLaFicha?.MecanicosFinal ?? 0;

    /// <summary>Qué porcentaje se está usando: el propio o el de la tabla.</summary>
    public string TextoMargenPublico => TextoMargen(MargenPublico, ListaPrecio.Publico);

    public string TextoMargenMayorista => TextoMargen(MargenMayorista, ListaPrecio.Mayorista);

    public string TextoMargenMecanicos => TextoMargen(MargenMecanicos, ListaPrecio.Mecanicos);

    partial void OnSeleccionadoChanged(ArticuloResumenDto? value)
    {
        ultimo = value?.Id ?? ultimo;
        if (!Editando && !sinCargarFicha)
        {
            _ = CargarFichaAsync(value);
        }
    }

    protected override void Filtrado()
    {
        BuscarSiCargado();
    }

    partial void OnListadoChanged(OpcionTexto value)
    {
        Limpiar();
        if (cargado)
        {
            _ = CargarPaginaAsync(1); // aunque haya otra búsqueda en curso: lo que se ve tiene que ser lo elegido
        }
    }

    partial void OnSoloWebChanged(bool value) => BuscarSiCargado();

    partial void OnSoloDestacadosChanged(bool value) => BuscarSiCargado();

    /// <summary>Vuelve todos los filtros a "Todos" y busca de nuevo.</summary>
    [RelayCommand]
    private async Task LimpiarFiltrosAsync()
    {
        cargado = false;
        FiltroTexto.Todos = true;
        FiltroCodigo.Todos = true;
        FiltroCodigoBarras.Todos = true;
        FiltroMarca.Todos = true;
        FiltroRubro.Todos = true;
        FiltroFamilia.Todos = true;
        FiltroProveedor.Todos = true;
        FiltroAlta.Todos = true;
        Listado = Listados[0];
        SoloWeb = false;
        SoloDestacados = false;
        cargado = true;
        await CargarPaginaAsync(1);
    }

    /// <summary>
    /// Búsquedas automáticas: al elegir una marca, rubro o familia de la lista, al cambiar una fecha
    /// y al volver a tildar "Todos". Lo que se escribe a mano (descripción, códigos) busca con Enter.
    /// </summary>
    private void EscucharFiltros()
    {
        foreach (var lista in new[] { FiltroMarca, FiltroRubro, FiltroFamilia })
        {
            lista.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(FiltroCampo.Texto) && (lista.Id is not null || lista.Valor is null))
                {
                    BuscarSiCargado();
                }
            };
        }

        foreach (var campo in new[] { FiltroTexto, FiltroCodigoBarras })
        {
            campo.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(FiltroCampo.Todos) && campo.Todos)
                {
                    BuscarSiCargado();
                }
            };
        }

        FiltroProveedor.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(FiltroCampo.Texto) && (FiltroProveedor.Elegido || FiltroProveedor.Valor is null))
            {
                BuscarSiCargado();
            }
        };
        FiltroCodigo.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(FiltroCodigo.Todos) && FiltroCodigo.Todos)
            {
                BuscarSiCargado();
            }
        };
        FiltroAlta.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(FiltroAlta.Desde) or nameof(FiltroAlta.Hasta))
            {
                BuscarSiCargado();
            }
        };
    }

    /// <summary>Al abrir: combos, cotización y primera página.</summary>
    public async Task IniciarAsync()
    {
        if (!escuchando)
        {
            EscucharFiltros();
            escuchando = true;
        }

        Ocupado = true;
        try
        {
            await CargarCombosAsync();
            var cot = await api.CotizacionVigenteAsync();
            Cotizacion = cot.Correcto ? cot.Valor : null;
            var tabla = veCostos ? (await api.ListarTramosAsync()).Valor : null;
            tramos = (tabla ?? []).Select(t => new TramoPrecio
            {
                CostoDesde = t.CostoDesde,
                MargenPublico = t.MargenPublico,
                MargenMayorista = t.MargenMayorista,
                MargenMecanicos = t.MargenMecanicos,
            }).ToList();
        }
        finally
        {
            Ocupado = false;
        }

        cargado = true;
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

    protected override void VolverALaLista() => Seleccionado = Articulos.FirstOrDefault(x => x.Id == ultimo) ?? Articulos.FirstOrDefault();

    /// <summary>Un renglón sin proveedor no cuenta, salvo que le hayan puesto un código o un precio.</summary>
    private List<RenglonProveedor> RenglonesCargados() =>
        Proveedores.Where(p => p.Proveedor.Valor is not null || p.CodigoArticulo.Trim().Length > 0 || p.Precio is not null).ToList();

    protected override object Datos => new
    {
        Articulo = ArticuloAGuardar([]),
        Proveedores = RenglonesCargados().Select(p => new { p.Proveedor.Id, p.Proveedor.Valor, p.CodigoArticulo, p.Precio, Moneda = p.Precio is null ? null : p.MonedaPrecio?.Valor }),
        fotoCambiada,
    };

    private GuardarArticuloDto ArticuloAGuardar(IReadOnlyList<GuardarArticuloProveedorDto> proveedores) => new(
        EsNuevo ? Codigo.Trim() is { Length: > 0 } pedido ? pedido : null : Ficha?.Codigo,
        Descripcion,
        Rubro?.Id,
        Familia?.Id,
        Marca?.Id,
        MonedaCosto.Valor,
        Costo ?? 0,
        MargenPublico,
        MargenMayorista,
        AlicuotaIva.Valor,
        CodigoBarras,
        CodigosAlternativos.Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
        Aplicaciones,
        StockMinimo ?? 0,
        Observaciones,
        PermiteStockNegativo,
        PublicarWeb,
        DestacadoWeb,
        DescripcionWeb,
        Ubicacion,
        MargenMecanicos,
        DescuentoMaximoPublico,
        DescuentoMaximoMayorista,
        DescuentoMaximoMecanicos,
        ImpuestoInterno ?? 0,
        GarantiaMeses,
        StockOptimo ?? 0,
        StockMaximo ?? 0,
        PosicionArancelaria,
        proveedores);

    protected override string? Revisar()
    {
        if (EsNuevo && !Codigo.Trim().All(char.IsAsciiDigit))
        {
            return "El código tiene que ser un número (o dejalo vacío para que se asigne solo).";
        }

        return RenglonesCargados().FirstOrDefault(p => p.Proveedor.Id is null) is not { } sinElegir ? null
            : sinElegir.Proveedor.Valor is { } escrito ? $"Solapa Proveedores: elegí de la lista el proveedor \"{escrito}\"."
            : "Solapa Proveedores: falta elegir un proveedor.";
    }

    protected override async Task<Enviado> EnviarAsync()
    {
        var nuevo = EsNuevo;
        var datos = ArticuloAGuardar(RenglonesCargados().Select(p => new GuardarArticuloProveedorDto(p.Proveedor.Id!.Value, p.CodigoArticulo, p.Precio, p.MonedaPrecio.Valor)).ToList());
        var r = nuevo ? await api.CrearArticuloAsync(datos) : await api.EditarArticuloAsync(Ficha!.Id, datos);
        if (r.Correcto && fotoCambiada)
        {
            var conFoto = await api.GuardarFotoArticuloAsync(r.Valor!.Id, Foto);
            if (!conFoto.Correcto)
            {
                // El artículo ya está: queda editando sobre él para reintentar solo la foto.
                EsNuevo = false;
                Ficha = r.Valor;
                Codigo = r.Valor.Codigo;
                ReemplazarEnLista(r.Valor);
                return new($"Se guardó el artículo pero no la foto: {conFoto.Error}");
            }

            r = conFoto;
            fotoCambiada = false;
            fotoDe = r.Valor!.Id;
        }

        return Enviado.De(r, async a =>
        {
            Mostrar(a);
            ReemplazarEnLista(a);
            if (a.Ubicacion is { } u && !Ubicaciones.Contains(u))
            {
                await CargarUbicacionesAsync();
            }
        }, nuevo ? $"Artículo {r.Valor?.Codigo} creado." : "Artículo guardado.");
    }

    protected override async Task<Enviado> CambiarActivoAsync(bool activo) => Enviado.De(await api.CambiarActivoArticuloAsync(Ficha!.Id, activo), a =>
    {
        // Si ya no es de la lista que se está viendo sale de ahí, y la ficha queda por si hay que volver atrás.
        if (Listado.Valor == "Todos" || Listado.Valor == (activo ? "Activos" : "Inactivos"))
        {
            ReemplazarEnLista(a);
        }
        else if (Articulos.FirstOrDefault(x => x.Id == a.Id) is { } fila)
        {
            sinCargarFicha = true;
            Articulos.Remove(fila);
            Total--;
            Seleccionado = null;
            sinCargarFicha = false;
        }

        Mostrar(a);
    }, activo ? "Artículo reactivado." : "El artículo pasó a los inactivos.");

    [RelayCommand(CanExecute = nameof(PuedeQuitarFoto))]
    private void QuitarFoto()
    {
        fotoCambiada = true;
        Foto = null;
    }

    private bool PuedeQuitarFoto() => HabilitaDatos && TieneFoto;

    /// <summary>La que se eligió del disco, de cualquier tamaño: se achica acá.</summary>
    public void PonerFoto(byte[] archivo)
    {
        Error = null;
        if (Fotos.Preparar(archivo) is not { } lista)
        {
            Error = "Ese archivo no es una imagen que se pueda leer.";
            return;
        }

        fotoCambiada = true;
        Foto = lista;
    }

    [RelayCommand(CanExecute = nameof(HabilitaDatos))]
    private void AgregarProveedor() => Sumar(new RenglonProveedor(FiltroProveedor.Opciones));

    private void Sumar(RenglonProveedor renglon)
    {
        Vigilar(renglon);
        Vigilar(renglon.Proveedor);
        Proveedores.Add(renglon);
    }

    [RelayCommand(CanExecute = nameof(HabilitaDatos))]
    private void QuitarProveedor(RenglonProveedor? renglon)
    {
        if (renglon is not null)
        {
            Proveedores.Remove(renglon);
            Comparar();
        }
    }

    private async Task CargarPaginaAsync(int numero)
    {
        var esta = Interlocked.Increment(ref ultimaBusqueda);
        Ocupado = true;
        Error = null;
        try
        {
            if (!CodigoValido(FiltroCodigo.Todos ? null : FiltroCodigo.Desde, out var desde)
                || !CodigoValido(FiltroCodigo.Todos ? null : FiltroCodigo.Hasta, out var hasta))
            {
                Error = "Los códigos desde y hasta tienen que ser números.";
                return;
            }

            if (new[] { FiltroMarca, FiltroRubro, FiltroFamilia }.FirstOrDefault(f => f.Invalido) is { } invalido)
            {
                Error = $"No hay ninguna {invalido.Nombre} que se llame \"{invalido.Valor}\".";
                return;
            }

            if (FiltroProveedor.Invalido)
            {
                Error = $"Elegí el proveedor de la lista: \"{FiltroProveedor.Valor}\" no es el código ni el nombre de uno solo.";
                return;
            }

            var alta = FiltroAlta.Vacio() ? (null, null) : (FiltroAlta.Desde, FiltroAlta.Hasta);

            var filtro = new FiltroArticulosDto(
                FiltroTexto.Valor,
                FiltroRubro.Id,
                FiltroFamilia.Id,
                FiltroMarca.Id,
                Listado.Valor == "Todos" ? true : null,
                desde,
                hasta,
                alta.Item1 is { } ad ? ComienzoDelDia(ad) : null,
                // "Hasta" incluye todo ese día.
                alta.Item2 is { } ah ? ComienzoDelDia(ah.AddDays(1)) : null,
                SoloWeb ? true : null,
                numero,
                TamanoPagina,
                FiltroCodigoBarras.Valor,
                SoloDestacados ? true : null,
                Listado.Valor == "Inactivos" ? true : null,
                FiltroProveedor.Id);
            var resultado = await api.BuscarArticulosAsync(filtro);
            if (esta != Volatile.Read(ref ultimaBusqueda))
            {
                return;
            }

            if (!resultado.Correcto)
            {
                Error = resultado.Error;
                return;
            }

            Articulos.Clear();
            foreach (var a in resultado.Valor!.Items)
            {
                Articulos.Add(a);
            }

            Total = resultado.Valor.Total;
            Pagina = resultado.Valor.Pagina;
            Seleccionado = Articulos.FirstOrDefault();
        }
        finally
        {
            if (esta == Volatile.Read(ref ultimaBusqueda))
            {
                Ocupado = false;
            }
        }
    }

    private async Task CargarFichaAsync(ArticuloResumenDto? resumen)
    {
        if (resumen is null)
        {
            Mostrar(null);
            return;
        }

        var resultado = await api.ObtenerArticuloAsync(resumen.Id);
        if (Editando)
        {
            return; // llegó tarde: ya se está escribiendo en la ficha
        }

        if (resultado.Correcto && Seleccionado?.Id == resumen.Id)
        {
            Mostrar(resultado.Valor);
        }
        else if (!resultado.Correcto)
        {
            Error = resultado.Error;
        }
    }

    private async Task CargarCombosAsync()
    {
        await Llenar("rubros", Rubros, FiltroRubro);
        await Llenar("familias", Familias, FiltroFamilia);
        await Llenar("marcas", Marcas, FiltroMarca);
        await CargarUbicacionesAsync();
        FiltroProveedor.Cargar(((await api.ProveedoresDeArticulosAsync()).Valor ?? [])
            .Select(p => new Opcion(p.Id, VistaModelos.FiltroProveedor.Rotulo(p.Codigo, p.RazonSocial))));

        async Task Llenar(string tipo, ObservableCollection<Opcion> ficha, FiltroLista filtro)
        {
            ficha.Clear();
            ficha.Add(new Opcion(null, "(ninguno)"));
            var lista = await api.ListarClasificacionAsync(tipo, inactivos: false);
            var opciones = (lista.Valor ?? []).Select(c => new Opcion(c.Id, c.Nombre)).ToList();
            foreach (var o in opciones)
            {
                ficha.Add(o);
            }

            filtro.Cargar(opciones);
        }
    }

    private async Task CargarUbicacionesAsync()
    {
        var lista = await api.ListarUbicacionesAsync();
        Ubicaciones.Clear();
        foreach (var u in lista.Valor ?? [])
        {
            Ubicaciones.Add(u);
        }
    }

    private void BuscarSiCargado()
    {
        if (cargado && !Ocupado)
        {
            _ = CargarPaginaAsync(1);
        }
    }

    private void ReemplazarEnLista(ArticuloDto a)
    {
        var resumen = new ArticuloResumenDto(a.Id, a.Codigo, a.Descripcion,
            Marcas.FirstOrDefault(m => m.Id == a.MarcaId && m.Id != null)?.Nombre,
            Rubros.FirstOrDefault(r => r.Id == a.RubroId && r.Id != null)?.Nombre,
            a.MonedaCosto, a.Costo, a.Precios, a.Activo, a.PublicarWeb, a.PermiteStockNegativo,
            Familias.FirstOrDefault(f => f.Id == a.FamiliaId && f.Id != null)?.Nombre,
            a.Proveedores?.FirstOrDefault()?.RazonSocial, a.Proveedores?.FirstOrDefault()?.CodigoArticulo);

        // Al cambiar la fila, el listado se queda un instante sin selección: no hay que vaciar la ficha ni volver a pedirla.
        sinCargarFicha = true;
        var existente = Articulos.FirstOrDefault(x => x.Id == a.Id);
        if (existente is null)
        {
            Articulos.Insert(0, resumen);
            Total++;
        }
        else
        {
            Articulos[Articulos.IndexOf(existente)] = resumen;
        }

        Seleccionado = resumen;
        sinCargarFicha = false;
    }

    private void Mostrar(ArticuloDto? articulo) => Cargar(() =>
    {
        Ficha = articulo;
        Restaurar();
    });

    protected override void Restaurar()
    {
        var a = Ficha;
        Codigo = a?.Codigo ?? "";
        Descripcion = a?.Descripcion ?? "";
        Rubro = Rubros.FirstOrDefault(r => r.Id == a?.RubroId) ?? Rubros.FirstOrDefault();
        Familia = Familias.FirstOrDefault(f => f.Id == a?.FamiliaId) ?? Familias.FirstOrDefault();
        Marca = Marcas.FirstOrDefault(m => m.Id == a?.MarcaId) ?? Marcas.FirstOrDefault();
        MonedaCosto = Monedas.FirstOrDefault(m => m.Valor == a?.MonedaCosto) ?? Monedas[0];
        Costo = a?.Costo;
        MargenPublico = a?.MargenPublico;
        MargenMayorista = a?.MargenMayorista;
        MargenMecanicos = a?.MargenMecanicos;
        DescuentoMaximoPublico = a?.DescuentoMaximoPublico;
        DescuentoMaximoMayorista = a?.DescuentoMaximoMayorista;
        DescuentoMaximoMecanicos = a?.DescuentoMaximoMecanicos;
        TextoCostoPromedio = a?.CostoPromedio is { } ppp
            ? $"Costo PPP: {ppp:C2} (promedio ponderado de lo comprado, sin IVA)"
            : "Costo PPP: se calcula con las compras que se carguen en el sistema.";
        AlicuotaIva = Alicuotas.FirstOrDefault(x => x.Valor == a?.AlicuotaIva) ?? Alicuotas[0];
        CodigoBarras = a?.CodigoBarras ?? "";
        CodigosAlternativos = a is null ? "" : string.Join(", ", a.CodigosAlternativos);
        Aplicaciones = a?.Aplicaciones ?? "";
        ImpuestoInterno = a?.ImpuestoInterno is > 0 ? a.ImpuestoInterno : null;
        GarantiaMeses = a?.GarantiaMeses;
        StockMinimo = a?.StockMinimo;
        StockOptimo = a is { StockOptimo: > 0 } ? a.StockOptimo : null;
        StockMaximo = a is { StockMaximo: > 0 } ? a.StockMaximo : null;
        Observaciones = a?.Observaciones ?? "";
        PermiteStockNegativo = a?.PermiteStockNegativo ?? true;
        PublicarWeb = a?.PublicarWeb ?? false;
        DestacadoWeb = a?.DestacadoWeb ?? false;
        DescripcionWeb = a?.DescripcionWeb ?? "";
        PosicionArancelaria = a?.PosicionArancelaria ?? "";
        _ = MostrarFotoAsync(a);
        Proveedores.Clear();
        foreach (var p in a?.Proveedores ?? [])
        {
            // Uno dado de baja no está para elegir, pero el que ya lo tiene lo conserva.
            var opcion = new Opcion(p.ProveedorId, VistaModelos.FiltroProveedor.Rotulo(p.Codigo, p.RazonSocial));
            var opciones = FiltroProveedor.Opciones.Any(o => o.Id == p.ProveedorId) ? FiltroProveedor.Opciones : [.. FiltroProveedor.Opciones, opcion];
            Sumar(new RenglonProveedor(opciones, opcion.Nombre, p.CodigoArticulo ?? "", p.UltimoIngreso, p.Precio, p.MonedaPrecio, p.VigenciaPrecio));
        }

        Ubicacion = a?.Ubicacion;
    }

    private static bool CodigoValido(string? texto, out int? codigo)
    {
        codigo = null;
        if (string.IsNullOrWhiteSpace(texto))
        {
            return true;
        }

        if (int.TryParse(texto.Trim(), out var n))
        {
            codigo = n;
            return true;
        }

        return false;
    }

    private static DateTimeOffset ComienzoDelDia(DateTime dia) =>
        new(dia.Date, TimeZoneInfo.Local.GetUtcOffset(dia.Date));

    private Articulo ArticuloDeLaFicha() => new()
    {
        Descripcion = Descripcion,
        MonedaCosto = Enum.Parse<Moneda>(MonedaCosto.Valor),
        Costo = Costo ?? 0,
        MargenPublico = MargenPublico,
        MargenMayorista = MargenMayorista,
        MargenMecanicos = MargenMecanicos,
        AlicuotaIva = Enum.Parse<Domain.Articulos.AlicuotaIva>(AlicuotaIva.Valor),
    };

    private TablaPrecios Tabla() => new(tramos, Cotizacion?.Valor ?? 0);

    private string TextoMargen(decimal? propio, ListaPrecio lista) => propio is not null
        ? "propio"
        : $"tabla: {Tabla().Margen(ArticuloDeLaFicha(), lista):0.##} %";
}
