using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Contratos.Clientes;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>
/// Una solapa "Descuentos por…" de la ficha del cliente: por rubro, por marca o por artículo. Los cambios se guardan
/// recién al guardar la ficha.
/// </summary>
public partial class DescuentosClienteViewModel(string tipo, IApiArticulos? api) : ObservableObject
{
    public bool EsArticulo => tipo == "Articulo";

    public string Titulo => tipo switch { "Rubro" => "Descuentos x rubros", "Marca" => "Descuentos x marcas", _ => "Descuentos x artículos" };

    public string NombreCampo => tipo == "Articulo" ? "Artículo" : tipo;

    public ObservableCollection<DescuentoClienteDto> Filas { get; } = [];

    /// <summary>Rubros o marcas para elegir.</summary>
    public ObservableCollection<ClasificacionDto> Opciones { get; } = [];

    /// <summary>Artículos que coinciden con la descripción escrita, cuando hay más de uno.</summary>
    public ObservableCollection<ArticuloResumenDto> Coincidencias { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AgregarCommand), nameof(ModificarCommand), nameof(QuitarCommand), nameof(QuitarTodosCommand))]
    private bool editable;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ModificarCommand), nameof(QuitarCommand))]
    private DescuentoClienteDto? seleccionada;

    [ObservableProperty] private ClasificacionDto? opcion;
    [ObservableProperty] private string codigo = "";
    [ObservableProperty] private string descripcion = "";
    [ObservableProperty] private decimal? porcentaje;
    [ObservableProperty] private ArticuloResumenDto? coincidencia;
    [ObservableProperty] private bool mostrarCoincidencias;
    [ObservableProperty] private string? error;

    /// <summary>La vista lleva el foco al %.</summary>
    public event Action? PorcentajePedido;

    private (Guid Id, string? Codigo, string Descripcion)? articulo;

    /// <summary>Se cargó un % y faltó tocar Agregar: al guardar se perdería.</summary>
    public bool HaySinAgregar => Porcentaje is > 0;

    public async Task IniciarAsync()
    {
        if (api is null || EsArticulo)
        {
            return;
        }

        foreach (var o in (await api.ListarClasificacionAsync(tipo == "Rubro" ? "rubros" : "marcas", inactivos: false)).Valor ?? [])
        {
            Opciones.Add(o);
        }
    }

    public void Mostrar(IEnumerable<DescuentoClienteDto> descuentos)
    {
        Filas.Clear();
        foreach (var d in descuentos.Where(d => d.Tipo == tipo))
        {
            Filas.Add(d);
        }

        LimpiarCarga();
        QuitarTodosCommand.NotifyCanExecuteChanged();
    }

    public IEnumerable<DescuentoClienteDto> Datos() => Filas;

    /// <summary>Enter en el código.</summary>
    [RelayCommand]
    public async Task BuscarCodigoAsync()
    {
        Error = null;
        if (api is null || Codigo.Trim() is not { Length: > 0 } buscado)
        {
            return;
        }

        var resultado = await api.ObtenerArticuloPorCodigoAsync(buscado);
        if (!resultado.Correcto || resultado.Valor is not { } a)
        {
            Error = resultado.Error ?? $"No hay ningún artículo con el código {buscado}.";
            return;
        }

        Usar(a.Id, a.Codigo, a.Descripcion);
    }

    /// <summary>Enter en la descripción: si hay una sola coincidencia la usa; si no, muestra la lista.</summary>
    [RelayCommand]
    public async Task BuscarDescripcionAsync()
    {
        Error = null;
        if (api is null || Descripcion.Trim() is not { Length: > 0 } buscada)
        {
            return;
        }

        var resultado = await api.BuscarArticulosAsync(new FiltroArticulosDto(Descripcion: buscada, Tamano: 50));
        if (!resultado.Correcto)
        {
            Error = resultado.Error;
            return;
        }

        Coincidencias.Clear();
        foreach (var a in resultado.Valor!.Items)
        {
            Coincidencias.Add(a);
        }

        switch (Coincidencias.Count)
        {
            case 0:
                Error = $"No hay ningún artículo que tenga \"{buscada}\".";
                break;
            case 1:
                Usar(Coincidencias[0].Id, Coincidencias[0].Codigo, Coincidencias[0].Descripcion);
                break;
            default:
                Coincidencia = Coincidencias[0];
                MostrarCoincidencias = true;
                break;
        }
    }

    /// <summary>Enter o doble clic en una coincidencia.</summary>
    [RelayCommand]
    public void ElegirCoincidencia()
    {
        if (Coincidencia is { } c)
        {
            Usar(c.Id, c.Codigo, c.Descripcion);
        }
    }

    private void Usar(Guid id, string codigoArticulo, string descripcionArticulo)
    {
        MostrarCoincidencias = false;
        Codigo = codigoArticulo;
        Descripcion = descripcionArticulo;
        articulo = (id, codigoArticulo, descripcionArticulo);
        PorcentajePedido?.Invoke();
    }

    [RelayCommand(CanExecute = nameof(Editable))]
    public void Agregar()
    {
        Error = null;
        (Guid Id, string? Codigo, string Descripcion)? elegido = EsArticulo
            ? articulo is { } a && a.Codigo == Codigo.Trim() ? a : null
            : Opcion is { } o ? (o.Id, null, o.Nombre) : null;
        if (elegido is not { } e)
        {
            Error = EsArticulo ? "Buscá el artículo por código o descripción (Enter) antes de agregarlo." : $"Elegí {(tipo == "Rubro" ? "el rubro" : "la marca")}.";
            return;
        }

        if (Porcentaje is not (> 0 and <= 100))
        {
            Error = "El descuento va de más de 0 a 100 %.";
            PorcentajePedido?.Invoke();
            return;
        }

        var fila = new DescuentoClienteDto(tipo, e.Id, Porcentaje.Value, e.Codigo, e.Descripcion);
        var existente = Filas.FirstOrDefault(f => f.Id == e.Id);
        if (existente is null)
        {
            Filas.Add(fila);
        }
        else
        {
            Filas[Filas.IndexOf(existente)] = fila;
        }

        LimpiarCarga();
        Seleccionada = fila;
        QuitarTodosCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Lleva el descuento elegido a los campos de arriba; Agregar lo reemplaza.</summary>
    [RelayCommand(CanExecute = nameof(PuedeTocar))]
    public void Modificar()
    {
        var fila = Seleccionada!;
        Error = null;
        if (EsArticulo)
        {
            Usar(fila.Id, fila.Codigo ?? "", fila.Descripcion ?? "");
        }
        else
        {
            if (Opciones.All(o => o.Id != fila.Id))
            {
                Opciones.Add(new ClasificacionDto(fila.Id, fila.Descripcion ?? "", false)); // dado de baja después
            }

            Opcion = Opciones.First(o => o.Id == fila.Id);
        }

        Porcentaje = fila.Porcentaje;
        PorcentajePedido?.Invoke();
    }

    [RelayCommand(CanExecute = nameof(PuedeTocar))]
    public void Quitar()
    {
        Filas.Remove(Seleccionada!);
        QuitarTodosCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(PuedeQuitarTodos))]
    public void QuitarTodos()
    {
        Filas.Clear();
        QuitarTodosCommand.NotifyCanExecuteChanged();
    }

    private bool PuedeTocar() => Editable && Seleccionada is not null;

    private bool PuedeQuitarTodos() => Editable && Filas.Count > 0;

    private void LimpiarCarga()
    {
        (Opcion, articulo, Porcentaje, Codigo, Descripcion) = (null, null, null, "", "");
        MostrarCoincidencias = false;
        Error = null;
    }
}
