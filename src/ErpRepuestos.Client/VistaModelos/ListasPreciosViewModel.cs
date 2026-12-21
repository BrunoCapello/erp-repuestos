using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Articulos;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Una fila editable de la tabla de precios.</summary>
public partial class FilaTramo : ObservableObject
{
    public Guid? Id { get; init; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EjemploPublico), nameof(EjemploMayorista), nameof(EjemploMecanicos))]
    private decimal? costoDesde;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EjemploPublico))]
    private decimal? margenPublico;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EjemploMayorista))]
    private decimal? margenMayorista;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EjemploMecanicos))]
    private decimal? margenMecanicos;

    /// <summary>Precio sin IVA de un artículo que cuesta exactamente el inicio del tramo, para controlar el porcentaje.</summary>
    public decimal EjemploPublico => Math.Round((CostoDesde ?? 0) * (1 + (MargenPublico ?? 0) / 100m), 2);

    public decimal EjemploMayorista => Math.Round((CostoDesde ?? 0) * (1 + (MargenMayorista ?? 0) / 100m), 2);

    public decimal EjemploMecanicos => Math.Round((CostoDesde ?? 0) * (1 + (MargenMecanicos ?? 0) / 100m), 2);
}

/// <summary>
/// Tabla de precios: tramos de costo con el porcentaje que se suma para la lista pública, la de mecánicos y la mayorista.
/// Se edita como una planilla y se guarda entera.
/// </summary>
public partial class ListasPreciosViewModel(IApiArticulos api, bool puedeEditar)
    : PestanaViewModel(Titulos.ListasPrecios, "Listas de precios por tramo de costo.")
{
    public bool PuedeEditarTabla { get; } = puedeEditar;

    public bool SoloLectura => !PuedeEditarTabla;

    public ObservableCollection<FilaTramo> Filas { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GuardarCommand), nameof(DescartarCommand))]
    private bool modificado;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(GuardarCommand))]
    private bool ocupado;

    [ObservableProperty] private string? mensaje;
    [ObservableProperty] private string? error;

    public async Task IniciarAsync()
    {
        var resultado = await api.ListarTramosAsync();
        Error = resultado.Error;
        Mostrar(resultado.Valor ?? []);
    }

    [RelayCommand(CanExecute = nameof(PuedeEditarTabla))]
    private void Agregar()
    {
        // El nuevo tramo empieza después del último, para que no choque.
        var ultimo = Filas.Select(f => f.CostoDesde ?? 0).DefaultIfEmpty(-1).Max();
        Agregar(new FilaTramo { CostoDesde = ultimo < 0 ? 0 : ultimo * 10 + (ultimo == 0 ? 100 : 0) });
        Modificado = true;
    }

    [RelayCommand(CanExecute = nameof(PuedeEditarTabla))]
    private void Quitar(FilaTramo fila)
    {
        fila.PropertyChanged -= AlCambiarFila;
        Filas.Remove(fila);
        Modificado = true;
    }

    [RelayCommand(CanExecute = nameof(PuedeGuardar))]
    private async Task GuardarAsync()
    {
        Mensaje = null;
        Ocupado = true;
        try
        {
            var tramos = Filas
                .Select(f => new TramoPrecioEditadoDto(f.Id, f.CostoDesde ?? 0, f.MargenPublico ?? 0, f.MargenMayorista ?? 0, f.MargenMecanicos ?? 0))
                .ToList();
            var resultado = await api.GuardarTramosAsync(tramos);
            Error = resultado.Error;
            if (resultado.Correcto)
            {
                Mostrar(resultado.Valor!);
                Mensaje = "Tabla guardada. Los precios de los artículos ya usan los porcentajes nuevos.";
            }
        }
        finally
        {
            Ocupado = false;
        }
    }

    [RelayCommand(CanExecute = nameof(Modificado))]
    private Task DescartarAsync()
    {
        Mensaje = null;
        return IniciarAsync();
    }

    private bool PuedeGuardar() => PuedeEditarTabla && Modificado && !Ocupado;

    private void Mostrar(IReadOnlyList<TramoPrecioDto> tramos)
    {
        foreach (var f in Filas)
        {
            f.PropertyChanged -= AlCambiarFila;
        }

        Filas.Clear();
        foreach (var t in tramos)
        {
            Agregar(new FilaTramo { Id = t.Id, CostoDesde = t.CostoDesde, MargenPublico = t.MargenPublico, MargenMayorista = t.MargenMayorista, MargenMecanicos = t.MargenMecanicos });
        }

        Modificado = false;
    }

    private void Agregar(FilaTramo fila)
    {
        fila.PropertyChanged += AlCambiarFila;
        Filas.Add(fila);
    }

    private void AlCambiarFila(object? sender, PropertyChangedEventArgs e) => Modificado = true;
}
