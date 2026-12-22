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
/// </summary>
public partial class ArticulosViewModel(IApiArticulos api, bool puedeEditar)
    : PestanaViewModel(Titulos.Articulos, "Artículos.")
{
    public const int TamanoPagina = 50;

    public static IReadOnlyList<OpcionTexto> Monedas { get; } =
        [new(nameof(Moneda.Pesos), "Pesos"), new(nameof(Moneda.Dolares), "Dólares")];

    public static IReadOnlyList<OpcionTexto> Alicuotas { get; } =
        [new(nameof(Domain.Articulos.AlicuotaIva.General), "21 %"), new(nameof(Domain.Articulos.AlicuotaIva.Reducida), "10,5 %"), new(nameof(Domain.Articulos.AlicuotaIva.Exento), "Exento")];

    public static IReadOnlyList<OpcionTexto> Listas { get; } =
        [new(nameof(ListaPrecio.Publico), "Consumidor final / minorista"), new(nameof(ListaPrecio.Mecanicos), "Mecánicos"), new(nameof(ListaPrecio.Mayorista), "Mayorista")];

    public bool PuedeEditarArticulos { get; } = puedeEditar;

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
    public FiltroCampo FiltroDescripcion { get; } = new();
    public FiltroRango<string> FiltroCodigo { get; } = new();
    public FiltroCampo FiltroCodigoBarras { get; } = new();
    public FiltroLista FiltroMarca { get; } = new("marca");
    public FiltroLista FiltroRubro { get; } = new("rubro");
    public FiltroLista FiltroFamilia { get; } = new("familia");
    public FiltroProveedor FiltroProveedor { get; } = new();

    /// <summary>El código que el proveedor le da al artículo.</summary>
    public FiltroCampo FiltroCodigoProveedor { get; } = new();
    public FiltroRango<DateTime?> FiltroAlta { get; } = new();

    // Combos de la ficha ("Ninguno")
    public ObservableCollection<Opcion> Rubros { get; } = [];
    public ObservableCollection<Opcion> Familias { get; } = [];
    public ObservableCollection<Opcion> Marcas { get; } = [];

    [ObservableProperty]
    private bool mostrarInactivos;

    /// <summary>Junto con <see cref="MostrarInactivos"/>: siempre queda tildado al menos uno de los dos.</summary>
    [ObservableProperty]
    private bool mostrarActivos = true;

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
    [NotifyCanExecuteChangedFor(nameof(EditarCommand), nameof(DarDeBajaCommand), nameof(ReactivarCommand))]
    private ArticuloResumenDto? seleccionado;

    /// <summary>La ficha completa del artículo seleccionado.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(EditarCommand), nameof(DarDeBajaCommand), nameof(ReactivarCommand))]
    [NotifyPropertyChangedFor(nameof(TituloFicha), nameof(TextoAlta), nameof(TextoCostoModificado))]
    private ArticuloDto? ficha;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NuevoCommand), nameof(EditarCommand), nameof(GuardarCommand),
        nameof(CancelarCommand), nameof(DarDeBajaCommand), nameof(ReactivarCommand), nameof(AgregarProveedorCommand), nameof(QuitarProveedorCommand), nameof(QuitarFotoCommand))]
    [NotifyPropertyChangedFor(nameof(SoloLectura), nameof(PuedeCambiarCodigo), nameof(TituloFicha))]
    private bool editando;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PuedeCambiarCodigo), nameof(TituloFicha), nameof(TextoAlta), nameof(TextoCostoModificado))]
    private bool esNuevo;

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

    [ObservableProperty] private string? mensaje;
    [ObservableProperty] private string? error;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(BuscarCommand), nameof(GuardarCommand))]
    private bool ocupado;

    private bool cargado;
    private bool escuchando;
    private bool sinCargarFicha;

    /// <summary>Número de la última búsqueda pedida: si llega la respuesta de una anterior, se descarta.</summary>
    private int ultimaBusqueda;

    public bool SoloLectura => !Editando;

    public bool PuedeCambiarCodigo => Editando && EsNuevo;

    public int TotalPaginas => Math.Max(1, (Total + TamanoPagina - 1) / TamanoPagina);

    public string TextoPagina => Total == 0 ? "Sin resultados" : $"Página {Pagina} de {TotalPaginas} · {Total} artículos";

    public string TextoCotizacion => Cotizacion is { } c
        ? $"Dólar: {c.Valor:C2} (desde el {c.Fecha.LocalDateTime:dd/MM/yyyy})"
        : "Dólar: sin cargar";

    /// <summary>Título de la ficha: "3054 · Pastillas de freno" o "Artículo nuevo".</summary>
    public string TituloFicha => EsNuevo && Editando
        ? "Artículo nuevo"
        : Ficha is { } f ? $"{f.Codigo} · {f.Descripcion}" : "";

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

    // Vista previa con los valores que se están escribiendo (misma cuenta que el servidor).
    public decimal PublicoNeto => Tabla().PrecioNeto(ArticuloDeLaFicha(), ListaPrecio.Publico);

    public decimal PublicoFinal => Tabla().PrecioFinal(ArticuloDeLaFicha(), ListaPrecio.Publico);

    public decimal MayoristaNeto => Tabla().PrecioNeto(ArticuloDeLaFicha(), ListaPrecio.Mayorista);

    public decimal MayoristaFinal => Tabla().PrecioFinal(ArticuloDeLaFicha(), ListaPrecio.Mayorista);

    public decimal MecanicosNeto => Tabla().PrecioNeto(ArticuloDeLaFicha(), ListaPrecio.Mecanicos);

    public decimal MecanicosFinal => Tabla().PrecioFinal(ArticuloDeLaFicha(), ListaPrecio.Mecanicos);

    /// <summary>Qué porcentaje se está usando: el propio o el de la tabla.</summary>
    public string TextoMargenPublico => TextoMargen(MargenPublico, ListaPrecio.Publico);

    public string TextoMargenMayorista => TextoMargen(MargenMayorista, ListaPrecio.Mayorista);

    public string TextoMargenMecanicos => TextoMargen(MargenMecanicos, ListaPrecio.Mecanicos);

    partial void OnSeleccionadoChanged(ArticuloResumenDto? value)
    {
        if (!Editando && !sinCargarFicha)
        {
            _ = CargarFichaAsync(value);
        }
    }

    partial void OnMostrarInactivosChanged(bool value)
    {
        MostrarActivos |= !value;
        BuscarSiCargado();
    }

    partial void OnMostrarActivosChanged(bool value)
    {
        MostrarInactivos |= !value;
        BuscarSiCargado();
    }

    partial void OnSoloWebChanged(bool value) => BuscarSiCargado();

    partial void OnSoloDestacadosChanged(bool value) => BuscarSiCargado();

    /// <summary>Vuelve todos los filtros a "Todos" y busca de nuevo.</summary>
    [RelayCommand]
    private async Task LimpiarFiltrosAsync()
    {
        cargado = false;
        FiltroDescripcion.Todos = true;
        FiltroCodigo.Todos = true;
        FiltroCodigoBarras.Todos = true;
        FiltroMarca.Todos = true;
        FiltroRubro.Todos = true;
        FiltroFamilia.Todos = true;
        FiltroProveedor.Todos = true;
        FiltroCodigoProveedor.Todos = true;
        FiltroAlta.Todos = true;
        MostrarInactivos = false;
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

        foreach (var campo in new[] { FiltroDescripcion, FiltroCodigoBarras, FiltroCodigoProveedor })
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
            var tabla = await api.ListarTramosAsync();
            tramos = (tabla.Valor ?? []).Select(t => new TramoPrecio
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

    private bool PuedeNuevo() => PuedeEditarArticulos && !Editando;

    [RelayCommand(CanExecute = nameof(PuedeEditar))]
    private void Editar()
    {
        EsNuevo = false;
        Limpiar();
        Editando = true;
    }

    private bool PuedeEditar() => PuedeEditarArticulos && !Editando && Ficha is not null;

    [RelayCommand(CanExecute = nameof(PuedeGuardar))]
    private async Task GuardarAsync()
    {
        Limpiar();
        string? codigoPedido = null;
        if (EsNuevo && Codigo.Trim().Length > 0)
        {
            codigoPedido = Codigo.Trim();
            if (!codigoPedido.All(char.IsAsciiDigit))
            {
                Error = "El código tiene que ser un número (o dejalo vacío para que se asigne solo).";
                return;
            }
        }

        // Un renglón sin proveedor no cuenta, salvo que le hayan puesto un código o un precio.
        var elegidos = Proveedores.Where(p => p.Proveedor.Valor is not null || p.CodigoArticulo.Trim().Length > 0 || p.Precio is not null).ToList();
        if (elegidos.FirstOrDefault(p => p.Proveedor.Id is null) is { } sinElegir)
        {
            Error = sinElegir.Proveedor.Valor is { } escrito ? $"Solapa Proveedores: elegí de la lista el proveedor \"{escrito}\"." : "Solapa Proveedores: falta elegir un proveedor.";
            return;
        }

        var datos = new GuardarArticuloDto(
            EsNuevo ? codigoPedido : Ficha?.Codigo,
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
            elegidos.Select(p => new GuardarArticuloProveedorDto(p.Proveedor.Id!.Value, p.CodigoArticulo, p.Precio, p.MonedaPrecio.Valor)).ToList());

        Ocupado = true;
        try
        {
            var resultado = EsNuevo ? await api.CrearArticuloAsync(datos) : await api.EditarArticuloAsync(Ficha!.Id, datos);
            if (!resultado.Correcto)
            {
                Error = resultado.Error;
                return;
            }

            if (fotoCambiada)
            {
                var conFoto = await api.GuardarFotoArticuloAsync(resultado.Valor!.Id, Foto);
                if (!conFoto.Correcto)
                {
                    // El artículo ya está: queda editando sobre él para reintentar solo la foto.
                    EsNuevo = false;
                    Ficha = resultado.Valor;
                    Codigo = resultado.Valor.Codigo;
                    ReemplazarEnLista(resultado.Valor);
                    Error = $"Se guardó el artículo pero no la foto: {conFoto.Error}";
                    return;
                }

                resultado = conFoto;
                fotoCambiada = false;
                fotoDe = resultado.Valor!.Id;
            }

            Editando = false;
            var nuevo = EsNuevo;
            EsNuevo = false;
            Ficha = resultado.Valor;
            MostrarEnFicha(Ficha);
            ReemplazarEnLista(resultado.Valor!);
            Mensaje = nuevo ? $"Artículo {resultado.Valor!.Codigo} creado." : "Artículo guardado.";
            if (resultado.Valor!.Ubicacion is { } u && !Ubicaciones.Contains(u))
            {
                await CargarUbicacionesAsync();
            }
        }
        finally
        {
            Ocupado = false;
        }
    }

    private bool PuedeGuardar() => Editando && !Ocupado;

    [RelayCommand(CanExecute = nameof(PuedeQuitarFoto))]
    private void QuitarFoto()
    {
        Foto = null;
        fotoCambiada = true;
    }

    private bool PuedeQuitarFoto() => Editando && TieneFoto;

    /// <summary>La que se eligió del disco, de cualquier tamaño: se achica acá.</summary>
    public void PonerFoto(byte[] archivo)
    {
        Error = null;
        if (Fotos.Preparar(archivo) is not { } lista)
        {
            Error = "Ese archivo no es una imagen que se pueda leer.";
            return;
        }

        Foto = lista;
        fotoCambiada = true;
    }

    [RelayCommand(CanExecute = nameof(EstaEditando))]
    private void AgregarProveedor() => Proveedores.Add(new RenglonProveedor(FiltroProveedor.Opciones));

    [RelayCommand(CanExecute = nameof(EstaEditando))]
    private void QuitarProveedor(RenglonProveedor? renglon)
    {
        if (renglon is not null)
        {
            Proveedores.Remove(renglon);
        }
    }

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
    private Task DarDeBajaAsync() => CambiarActivoAsync(false, "Artículo dado de baja.");

    private bool PuedeDarDeBaja() => PuedeEditarArticulos && !Editando && Ficha is { Activo: true };

    [RelayCommand(CanExecute = nameof(PuedeReactivar))]
    private Task ReactivarAsync() => CambiarActivoAsync(true, "Artículo reactivado.");

    private bool PuedeReactivar() => PuedeEditarArticulos && !Editando && Ficha is { Activo: false };

    private async Task CambiarActivoAsync(bool activo, string mensajeOk)
    {
        Limpiar();
        var resultado = await api.CambiarActivoArticuloAsync(Ficha!.Id, activo);
        if (!resultado.Correcto)
        {
            Error = resultado.Error;
            return;
        }

        Ficha = resultado.Valor;
        ReemplazarEnLista(resultado.Valor!);
        Mensaje = mensajeOk;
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
                null,
                FiltroRubro.Id,
                FiltroFamilia.Id,
                FiltroMarca.Id,
                MostrarInactivos ? true : null,
                desde,
                hasta,
                alta.Item1 is { } ad ? ComienzoDelDia(ad) : null,
                // "Hasta" incluye todo ese día.
                alta.Item2 is { } ah ? ComienzoDelDia(ah.AddDays(1)) : null,
                SoloWeb ? true : null,
                numero,
                TamanoPagina,
                FiltroDescripcion.Valor,
                FiltroCodigoBarras.Valor,
                SoloDestacados ? true : null,
                MostrarActivos ? null : true,
                FiltroProveedor.Id,
                FiltroCodigoProveedor.Valor);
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
            Ficha = null;
            MostrarEnFicha(null);
            return;
        }

        var resultado = await api.ObtenerArticuloAsync(resumen.Id);
        if (Editando)
        {
            return; // llegó tarde: ya se está escribiendo en la ficha
        }

        if (resultado.Correcto && Seleccionado?.Id == resumen.Id)
        {
            MostrarEnFicha(resultado.Valor);
            Ficha = resultado.Valor;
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

    private void MostrarEnFicha(ArticuloDto? a)
    {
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
            Proveedores.Add(new RenglonProveedor(opciones, opcion.Nombre, p.CodigoArticulo ?? "", p.UltimoIngreso, p.Precio, p.MonedaPrecio, p.VigenciaPrecio));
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

    private void Limpiar()
    {
        Mensaje = null;
        Error = null;
    }
}
