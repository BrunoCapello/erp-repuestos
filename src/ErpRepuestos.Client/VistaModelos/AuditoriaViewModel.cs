using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Configuracion;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>
/// Visor de auditoría (solo lectura): filtros arriba, listado paginado y, al elegir un registro,
/// el detalle de qué cambió (antes y después).
/// </summary>
public partial class AuditoriaViewModel(IApiAuditoria api, TimeProvider? reloj = null)
    : PestanaViewModel(Titulos.Auditoria, "Quién hizo qué y cuándo.")
{
    public const int TamanoPagina = 50;
    private static readonly OpcionDto Todas = new("", "Todas");
    private const string TodosLosUsuarios = "Todos";

    private readonly TimeProvider reloj = reloj ?? TimeProvider.System;
    private bool filtrosCargados;

    public ObservableCollection<string> Usuarios { get; } = [TodosLosUsuarios];

    public ObservableCollection<OpcionDto> Acciones { get; } = [Todas];

    public ObservableCollection<OpcionDto> Entidades { get; } = [Todas];

    public ObservableCollection<RegistroAuditoriaDto> Registros { get; } = [];

    /// <summary>Por defecto, la última semana.</summary>
    [ObservableProperty]
    private DateTime? desde;

    [ObservableProperty]
    private DateTime? hasta;

    [ObservableProperty]
    private string usuario = TodosLosUsuarios;

    [ObservableProperty]
    private OpcionDto accion = Todas;

    [ObservableProperty]
    private OpcionDto entidad = Todas;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HaySeleccion))]
    private RegistroAuditoriaDto? seleccionado;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoPagina))]
    [NotifyCanExecuteChangedFor(nameof(AnteriorCommand), nameof(SiguienteCommand))]
    private int pagina = 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoPagina), nameof(TotalPaginas))]
    [NotifyCanExecuteChangedFor(nameof(AnteriorCommand), nameof(SiguienteCommand))]
    private int total;

    [ObservableProperty]
    private string? error;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(BuscarCommand), nameof(AnteriorCommand), nameof(SiguienteCommand))]
    private bool ocupado;

    public bool HaySeleccion => Seleccionado is not null;

    public int TotalPaginas => Math.Max(1, (Total + TamanoPagina - 1) / TamanoPagina);

    public string TextoPagina => Total == 0 ? "Sin resultados" : $"Página {Pagina} de {TotalPaginas} · {Total} registros";

    /// <summary>Al abrir la pantalla: carga los filtros y la última semana.</summary>
    public async Task IniciarAsync()
    {
        Desde ??= reloj.GetLocalNow().Date.AddDays(-7);
        await BuscarAsync();
    }

    [RelayCommand(CanExecute = nameof(NoOcupado))]
    private Task BuscarAsync() => CargarAsync(1);

    [RelayCommand(CanExecute = nameof(HayAnterior))]
    private Task AnteriorAsync() => CargarAsync(Pagina - 1);

    [RelayCommand(CanExecute = nameof(HaySiguiente))]
    private Task SiguienteAsync() => CargarAsync(Pagina + 1);

    [RelayCommand]
    private Task LimpiarFiltrosAsync()
    {
        Desde = null;
        Hasta = null;
        Usuario = TodosLosUsuarios;
        Accion = Todas;
        Entidad = Todas;
        return CargarAsync(1);
    }

    private bool NoOcupado() => !Ocupado;

    private bool HayAnterior() => !Ocupado && Pagina > 1;

    private bool HaySiguiente() => !Ocupado && Pagina < TotalPaginas;

    private async Task CargarAsync(int numero)
    {
        Ocupado = true;
        Error = null;
        try
        {
            if (!filtrosCargados)
            {
                await CargarFiltrosAsync();
            }

            var resultado = await api.ConsultarAuditoriaAsync(
                Desde is { } d ? new DateTimeOffset(d.Date, reloj.LocalTimeZone.GetUtcOffset(d.Date)) : null,
                // "Hasta" incluye todo ese día.
                Hasta is { } h ? new DateTimeOffset(h.Date.AddDays(1), reloj.LocalTimeZone.GetUtcOffset(h.Date.AddDays(1))) : null,
                Usuario == TodosLosUsuarios ? null : Usuario,
                Accion.Valor,
                Entidad.Valor,
                numero,
                TamanoPagina);

            if (!resultado.Correcto)
            {
                Error = resultado.Error;
                return;
            }

            Registros.Clear();
            foreach (var r in resultado.Valor!.Items)
            {
                Registros.Add(r);
            }

            Total = resultado.Valor.Total;
            Pagina = resultado.Valor.Pagina;
            Seleccionado = Registros.FirstOrDefault();
        }
        finally
        {
            Ocupado = false;
        }
    }

    private async Task CargarFiltrosAsync()
    {
        var filtros = await api.FiltrosAuditoriaAsync();
        if (!filtros.Correcto)
        {
            return;
        }

        foreach (var u in filtros.Valor!.Usuarios)
        {
            Usuarios.Add(u);
        }

        foreach (var a in filtros.Valor.Acciones)
        {
            Acciones.Add(a);
        }

        foreach (var e in filtros.Valor.Entidades)
        {
            Entidades.Add(e);
        }

        filtrosCargados = true;
    }
}
