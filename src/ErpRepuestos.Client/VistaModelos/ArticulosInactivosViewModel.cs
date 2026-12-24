using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Articulos;

namespace ErpRepuestos.Client.VistaModelos;

public sealed partial class FilaInactivo(ArticuloInactivoDto dato, bool marcado) : ObservableObject
{
    public ArticuloInactivoDto Dato { get; } = dato;

    [ObservableProperty]
    private bool marcado = marcado;

    /// <summary>Con stock o en un pedido: se sigue trabajando, así que no se pasa salvo que se lo tilde.</summary>
    public bool EnUso => Dato.Stock != 0 || Dato.Pedido != 0;
}

/// <summary>
/// Los artículos que no se trabajan. No salen al vender, pedir, comprar ni en las listas; acá se buscan, se reactivan y se pasan varios
/// juntos pegando los códigos.
/// </summary>
public sealed partial class ArticulosInactivosViewModel(IApiArticulos api, bool puedeEditar)
    : PestanaViewModel(Titulos.ArticulosInactivos, "Los que no se trabajan: no salen en ninguna búsqueda.")
{
    private int ultimaBusqueda;

    public bool PuedeEditar { get; } = puedeEditar;

    public ObservableCollection<FilaInactivo> Filas { get; } = [];

    /// <summary>Los que se van a pasar a inactivos, para revisarlos antes.</summary>
    public ObservableCollection<FilaInactivo> Revision { get; } = [];

    [ObservableProperty]
    private string busqueda = "";

    [ObservableProperty]
    private int pagina = 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoPagina))]
    [NotifyCanExecuteChangedFor(nameof(SiguienteCommand), nameof(AnteriorCommand))]
    private int total;

    [ObservableProperty]
    private int paginas = 1;

    [ObservableProperty]
    private string? error;

    [ObservableProperty]
    private string? mensaje;

    [ObservableProperty]
    private bool enPasar;

    /// <summary>Uno por renglón, como se copian de una columna de Excel.</summary>
    [ObservableProperty]
    private string codigos = "";

    [ObservableProperty]
    private bool revisado;

    [ObservableProperty]
    private string? errorPasar;

    [ObservableProperty]
    private string textoRevision = "";

    public string TextoPagina => $"Página {Pagina} de {Paginas} · {Total} {(Total == 1 ? "artículo" : "artículos")}";

    /// <summary>Si se cambian los códigos hay que revisar otra vez.</summary>
    partial void OnCodigosChanged(string value) => Revisado = false;

    [RelayCommand]
    public Task ActualizarAsync() => CargarAsync(1);

    [RelayCommand(CanExecute = nameof(HaySiguiente))]
    private Task SiguienteAsync() => CargarAsync(Pagina + 1);

    private bool HaySiguiente() => Pagina < Paginas;

    [RelayCommand(CanExecute = nameof(HayAnterior))]
    private Task AnteriorAsync() => CargarAsync(Pagina - 1);

    private bool HayAnterior() => Pagina > 1;

    [RelayCommand]
    private void MarcarTodos()
    {
        var marcar = Filas.Any(f => !f.Marcado);
        foreach (var f in Filas)
        {
            f.Marcado = marcar;
        }
    }

    [RelayCommand]
    private async Task ReactivarAsync()
    {
        (Error, Mensaje) = (null, null);
        var elegidos = Filas.Where(f => f.Marcado).Select(f => f.Dato.Codigo).ToList();
        if (elegidos.Count == 0)
        {
            Error = "Tildá los artículos que querés reactivar.";
            return;
        }

        var r = await api.CambiarActivosAsync(new CambiarActivosDto(elegidos, Activo: true));
        if (r.Valor is not { } hecho)
        {
            Error = r.Error;
            return;
        }

        await CargarAsync(1);
        Mensaje = Cuantos(hecho.Articulos.Count, "artículo reactivado.", "artículos reactivados.");
    }

    [RelayCommand]
    private void AbrirPasar()
    {
        (Codigos, Revisado, ErrorPasar, EnPasar) = ("", false, null, true);
        Revision.Clear();
    }

    [RelayCommand]
    private void CerrarPasar() => EnPasar = false;

    [RelayCommand]
    private async Task RevisarAsync()
    {
        ErrorPasar = null;
        var r = await api.CambiarActivosAsync(new CambiarActivosDto(Leer(Codigos), Activo: false, Simular: true));
        if (r.Valor is not { } v)
        {
            ErrorPasar = r.Error;
            return;
        }

        Revision.Clear();
        // Los que están en uso van primero y sin tildar, para que no se pasen sin querer entre cientos.
        foreach (var fila in v.Articulos.Select(a => new FilaInactivo(a, true)).OrderByDescending(f => f.EnUso))
        {
            fila.Marcado = !fila.EnUso;
            Revision.Add(fila);
        }

        List<string> partes = [Cuantos(v.Articulos.Count, "artículo para pasar.", "artículos para pasar.")];
        var enUso = Revision.Count(f => f.EnUso);
        if (enUso > 0)
        {
            partes.Add(Cuantos(enUso, "tiene stock o está en un pedido: quedó sin tildar.", "tienen stock o están en un pedido: quedaron sin tildar."));
        }

        if (v.YaEstaban.Count > 0)
        {
            partes.Add(Cuantos(v.YaEstaban.Count, "ya estaba inactivo.", "ya estaban inactivos."));
        }

        if (v.NoEncontrados.Count > 0)
        {
            const int mostrar = 15;
            partes.Add($"No existen: {string.Join(", ", v.NoEncontrados.Take(mostrar))}{(v.NoEncontrados.Count > mostrar ? $" y {v.NoEncontrados.Count - mostrar} más" : "")}. "
                + "Fijate si Excel les sacó los ceros de adelante.");
        }

        TextoRevision = string.Join(" ", partes);
        Revisado = true;
    }

    /// <summary>Toma los códigos de un archivo CSV sin pasar por Excel, que les saca los ceros de adelante, y los revisa.</summary>
    public Task CargarArchivoAsync(string texto)
    {
        Codigos = string.Join('\n', Leer(texto));
        return RevisarAsync();
    }

    [RelayCommand]
    private async Task PasarAsync()
    {
        var elegidos = Revision.Where(f => f.Marcado).Select(f => f.Dato.Codigo).ToList();
        if (elegidos.Count == 0)
        {
            ErrorPasar = "No hay ninguno tildado.";
            return;
        }

        var r = await api.CambiarActivosAsync(new CambiarActivosDto(elegidos, Activo: false));
        if (r.Valor is not { } hecho)
        {
            ErrorPasar = r.Error;
            return;
        }

        EnPasar = false;
        Busqueda = "";
        await CargarAsync(1);
        Mensaje = Cuantos(hecho.Articulos.Count, "artículo pasó a inactivos.", "artículos pasaron a inactivos.");
    }

    private async Task CargarAsync(int numero)
    {
        (Error, Mensaje) = (null, null);
        var esta = ++ultimaBusqueda;
        var r = await api.ArticulosInactivosAsync(Busqueda, numero);
        if (esta != ultimaBusqueda)
        {
            return;
        }

        if (r.Valor is not { } p)
        {
            Error = r.Error;
            return;
        }

        Filas.Clear();
        foreach (var a in p.Items)
        {
            Filas.Add(new FilaInactivo(a, false));
        }

        Pagina = p.Pagina;
        Paginas = Math.Max(1, (int)Math.Ceiling(p.Total / (double)p.TamanoPagina));
        Total = p.Total;
        OnPropertyChanged(nameof(TextoPagina));
        SiguienteCommand.NotifyCanExecuteChanged();
        AnteriorCommand.NotifyCanExecuteChanged();
    }

    /// <summary>De cada renglón se toma la primera columna, por si vino más de una. El título de la columna se saltea.</summary>
    private static List<string> Leer(string texto)
    {
        var codigos = texto.TrimStart('\uFEFF').Split(['\n', '\r'], StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Split(['\t', ';', ','])[0].Trim(' ', '"')).Where(c => c.Length > 0).ToList();
        return codigos is [var titulo, _, ..] && !titulo.Any(char.IsDigit) ? codigos[1..] : codigos;
    }

    private static string Cuantos(int n, string uno, string varios) => $"{n} {(n == 1 ? uno : varios)}";
}
