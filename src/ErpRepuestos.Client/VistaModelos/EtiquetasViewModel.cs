using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Impresion;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Contratos.Compras;
using ErpRepuestos.Contratos.Configuracion;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Un artículo y cuántas etiquetas se le hacen.</summary>
public sealed partial class FilaEtiqueta(ArticuloDto articulo, int cantidad) : ObservableObject
{
    public ArticuloDto Articulo { get; } = articulo;

    public string Codigo => Articulo.Codigo;

    public string Descripcion => Articulo.Descripcion;

    [ObservableProperty]
    private int cantidad = cantidad;
}

/// <summary>Una plancha de las que se consiguen en librerías.</summary>
public sealed record MedidaPlancha(string Nombre, FormatoEtiquetasDto? Formato)
{
    public override string ToString() => Nombre;
}

/// <summary>Stock → Etiquetas: se arma la lista de artículos y sale en planchas A4 autoadhesivas.</summary>
public sealed partial class EtiquetasViewModel(IApiArticulos api, IApiEmpresa apiEmpresa) : PestanaViewModel(Titulos.Etiquetas, "")
{
    /// <summary>Tope por impresión: 2000 etiquetas son más de 80 hojas.</summary>
    public const int Maximo = 2000;

    private static readonly MedidaPlancha Otra = new("Otra medida", null);

    private DatosEtiquetasDto datos = new(new FormatoEtiquetasDto(), "", null);
    private bool cargando;
    private int ultimaBusqueda;

    public static IReadOnlyList<MedidaPlancha> Medidas { get; } =
    [
        new("44 por hoja (47 x 20,8 mm)", new()), // hoja común, para recortar
        new("24 por hoja (70 x 37 mm)", new(3, 8, 70, 37, 0, 0.5m, 0, 0, ConBordes: false)),
        new("21 por hoja (63,5 x 38,1 mm)", new(3, 7, 63.5m, 38.1m, 7.25m, 15.15m, 2.5m, 0, ConBordes: false)),
        new("65 por hoja (38,1 x 21,2 mm)", new(5, 13, 38.1m, 21.2m, 4.75m, 10.7m, 2.5m, 0, ConBordes: false)),
        Otra,
    ];

    // ---------- Artículos ----------

    public ObservableCollection<FilaEtiqueta> Filas { get; } = [];

    public ObservableCollection<ArticuloResumenDto> Encontrados { get; } = [];

    /// <summary>Código o parte de la descripción. Enter busca.</summary>
    [ObservableProperty]
    private string busqueda = "";

    [ObservableProperty]
    private ArticuloResumenDto? encontrado;

    [ObservableProperty]
    private bool eligiendo;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(QuitarCommand))]
    private FilaEtiqueta? seleccionada;

    /// <summary>"Busqueda", "Cantidad" o "Encontrados": la vista pone el foco ahí.</summary>
    public event Action<string>? FocoPedido;

    // ---------- Plancha ----------

    [ObservableProperty]
    private MedidaPlancha medida = Medidas[0];

    [ObservableProperty]
    private decimal? columnas = 4;

    [ObservableProperty]
    private decimal? filasPlancha = 11;

    [ObservableProperty]
    private decimal? ancho = 47;

    [ObservableProperty]
    private decimal? alto = 20.8m;

    [ObservableProperty]
    private decimal? izquierda = 4.4m;

    [ObservableProperty]
    private decimal? arriba = 9.1m;

    [ObservableProperty]
    private decimal? entreColumnas = 4.4m;

    [ObservableProperty]
    private decimal? entreFilas = 5;

    [ObservableProperty]
    private bool conLogo = true;

    [ObservableProperty]
    private bool conPrecio;

    [ObservableProperty]
    private bool conBordes = true;

    /// <summary>Para seguir una plancha ya empezada.</summary>
    [ObservableProperty]
    private decimal? primera = 1;

    /// <summary>La primera hoja, en PNG.</summary>
    [ObservableProperty]
    private byte[]? muestra;

    [ObservableProperty]
    private string resumen = "";

    [ObservableProperty]
    private string? error;

    [ObservableProperty]
    private string? mensaje;

    private FormatoEtiquetasDto Formato => new((int)(Columnas ?? 0), (int)(FilasPlancha ?? 0), Ancho ?? 0, Alto ?? 0, Izquierda ?? 0, Arriba ?? 0,
        EntreColumnas ?? 0, EntreFilas ?? 0, ConLogo, ConPrecio, ConBordes);

    public async Task IniciarAsync()
    {
        var r = await apiEmpresa.EtiquetasAsync();
        Error = r.Error;
        if (r.Correcto)
        {
            datos = r.Valor!;
            var f = datos.Formato;
            Medir(f);
            cargando = true;
            (ConLogo, ConPrecio, ConBordes) = (f.ConLogo, f.ConPrecio, f.ConBordes);
            cargando = false;
        }

        Actualizar();
        FocoPedido?.Invoke("Busqueda");
    }

    private void Medir(FormatoEtiquetasDto f)
    {
        cargando = true;
        (Columnas, FilasPlancha, Ancho, Alto, Izquierda, Arriba, EntreColumnas, EntreFilas) =
            (f.Columnas, f.Filas, f.Ancho, f.Alto, f.Izquierda, f.Arriba, f.EntreColumnas, f.EntreFilas);
        Medida = Parecida();
        cargando = false;
    }

    private MedidaPlancha Parecida()
    {
        var actual = Formato;
        return Medidas.FirstOrDefault(m => m.Formato is { } f
            && f with { ConLogo = actual.ConLogo, ConPrecio = actual.ConPrecio, ConBordes = actual.ConBordes } == actual) ?? Otra;
    }

    partial void OnMedidaChanged(MedidaPlancha value)
    {
        if (!cargando && value?.Formato is { } f)
        {
            Medir(f);
            cargando = true;
            ConBordes = f.ConBordes; // en una plancha troquelada el borde sobra
            cargando = false;
            Actualizar();
        }
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (cargando)
        {
            return;
        }

        if (e.PropertyName is nameof(Columnas) or nameof(FilasPlancha) or nameof(Ancho) or nameof(Alto) or nameof(Izquierda) or nameof(Arriba)
            or nameof(EntreColumnas) or nameof(EntreFilas))
        {
            cargando = true;
            Medida = Parecida();
            cargando = false;
            Actualizar();
        }
        else if (e.PropertyName is nameof(ConLogo) or nameof(ConPrecio) or nameof(ConBordes) or nameof(Primera))
        {
            Actualizar();
        }
    }

    /// <summary>Enter en el buscador: un código exacto se agrega; si no, se elige de la lista.</summary>
    [RelayCommand]
    public async Task BuscarAsync()
    {
        var texto = Busqueda.Trim();
        if (texto.Length == 0)
        {
            return;
        }

        var esta = ++ultimaBusqueda;
        Error = Mensaje = null;
        var exacto = await api.ObtenerArticuloPorCodigoAsync(texto);
        if (esta != ultimaBusqueda)
        {
            return;
        }

        if (exacto.Valor is { } articulo)
        {
            Agregar(articulo, 1);
            return;
        }

        var r = await api.BuscarArticulosAsync(new FiltroArticulosDto(Descripcion: texto, Tamano: 50));
        if (esta != ultimaBusqueda)
        {
            return;
        }

        Error = exacto.Error ?? r.Error;
        Encontrados.Clear();
        foreach (var a in r.Valor?.Items ?? [])
        {
            Encontrados.Add(a);
        }

        Encontrado = Encontrados.FirstOrDefault();
        Eligiendo = Encontrado is not null;
        if (Eligiendo)
        {
            FocoPedido?.Invoke("Encontrados");
        }
        else
        {
            Error ??= $"No hay un artículo con el código \"{texto}\" ni con esas palabras en la descripción.";
        }
    }

    [RelayCommand]
    public async Task ElegirAsync()
    {
        if (Encontrado is not { } e)
        {
            return;
        }

        var r = await api.ObtenerArticuloAsync(e.Id);
        Error = r.Error;
        if (r.Valor is { } articulo)
        {
            Agregar(articulo, 1);
        }
    }

    [RelayCommand]
    public void CerrarBusqueda()
    {
        Eligiendo = false;
        FocoPedido?.Invoke("Busqueda");
    }

    private void Agregar(ArticuloDto articulo, int cantidad, bool enfocar = true)
    {
        Eligiendo = false;
        Busqueda = "";
        var fila = Filas.FirstOrDefault(f => f.Articulo.Id == articulo.Id);
        if (fila is null)
        {
            fila = new FilaEtiqueta(articulo, cantidad);
            fila.PropertyChanged += (_, _) => Actualizar();
            Filas.Add(fila);
        }
        else
        {
            fila.Cantidad += cantidad;
        }

        Seleccionada = fila;
        Actualizar();
        if (enfocar)
        {
            FocoPedido?.Invoke("Cantidad");
        }
    }

    /// <summary>Los artículos de una factura de proveedor, con una etiqueta por unidad.</summary>
    public async Task TraerAsync(CompraDto compra)
    {
        Error = Mensaje = null;
        foreach (var i in compra.Items.Where(i => i.ArticuloId is not null && i.Cantidad >= 1))
        {
            var r = await api.ObtenerArticuloAsync(i.ArticuloId!.Value);
            if (r.Valor is not { } articulo)
            {
                Error = r.Error;
                return;
            }

            Agregar(articulo, (int)Math.Ceiling(Math.Min(i.Cantidad, Maximo)), enfocar: false);
        }

        Mensaje = $"Se cargaron los artículos de {compra.NumeroCompleto}.";
    }

    private bool HaySeleccionada() => Seleccionada is not null;

    [RelayCommand(CanExecute = nameof(HaySeleccionada))]
    public void Quitar()
    {
        Filas.Remove(Seleccionada!);
        Seleccionada = Filas.LastOrDefault();
        Actualizar();
    }

    [RelayCommand]
    public void Vaciar()
    {
        Filas.Clear();
        Mensaje = null;
        Actualizar();
        FocoPedido?.Invoke("Busqueda");
    }

    [RelayCommand]
    public async Task GuardarFormatoAsync()
    {
        Mensaje = null;
        var r = await apiEmpresa.GuardarFormatoEtiquetasAsync(Formato);
        Error = r.Error;
        if (r.Correcto)
        {
            Mensaje = "Formato guardado: queda para la próxima vez, en todas las PC.";
        }
    }

    [RelayCommand]
    public void Imprimir()
    {
        if (Plancha() is not { } plancha)
        {
            return;
        }

        Error = null;
        if (Filas.All(f => f.Cantidad <= 0))
        {
            Error = "Agregá los artículos y cuántas etiquetas querés de cada uno.";
            return;
        }

        if (Filas.Sum(f => (long)Math.Max(0, f.Cantidad)) > Maximo)
        {
            Error = $"Son demasiadas etiquetas para una impresión: hasta {Maximo}.";
            return;
        }

        PedirImpresion(plancha);
    }

    /// <summary>null si la medida no sirve: el motivo queda en el resumen.</summary>
    private PlanchaEtiquetas? Plancha()
    {
        var f = Formato;
        if (f.Columnas < 1 || f.Filas < 1 || f.Ancho < 20 || f.Alto < 10
            || f.Izquierda + f.Columnas * f.Ancho + (f.Columnas - 1) * f.EntreColumnas > 210
            || f.Arriba + f.Filas * f.Alto + (f.Filas - 1) * f.EntreFilas > 297)
        {
            return null;
        }

        var etiquetas = Filas
            .SelectMany(x => Enumerable.Repeat(new Etiqueta(x.Codigo, x.Descripcion, CodigoBarras.SePuede(x.Articulo.CodigoBarras) ? x.Articulo.CodigoBarras! : x.Codigo,
                ConPrecio ? $"$ {x.Articulo.Precios.PublicoFinal:N2}" : null), Math.Clamp(x.Cantidad, 0, Maximo)))
            .Take(Maximo)
            .ToList();
        return new PlanchaEtiquetas(datos with { Formato = f }, etiquetas, (int)(Primera ?? 1));
    }

    private void Actualizar()
    {
        var plancha = Plancha();
        if (plancha is null)
        {
            Muestra = null;
            Resumen = "Con estas medidas la plancha no entra en una hoja A4 (210 x 297 mm) o la etiqueta es muy chica (mínimo 20 x 10 mm).";
            return;
        }

        var cantidad = Filas.Sum(f => (long)Math.Max(0, f.Cantidad));
        Resumen = cantidad == 0 ? $"{plancha.PorHoja} etiquetas por hoja."
            : $"{cantidad} etiqueta{(cantidad == 1 ? "" : "s")} en {plancha.CantidadHojas} hoja{(plancha.CantidadHojas == 1 ? "" : "s")}.";
        Muestra = plancha.Muestra(100);
    }
}
