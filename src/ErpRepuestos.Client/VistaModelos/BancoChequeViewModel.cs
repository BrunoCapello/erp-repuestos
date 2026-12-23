using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Contratos.Tesoreria;
using ErpRepuestos.Domain.Tesoreria;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>
/// Banco, sucursal y número de un cheque de terceros. El banco y la sucursal se buscan por número o por nombre; en el
/// número se puede escribir el completo (banco, sucursal y cheque: 14 cifras) y se reparte solo. Si el banco o la
/// sucursal no están, se agregan desde acá.
/// </summary>
public sealed partial class BancoChequeViewModel : ObservableObject
{
    private readonly CatalogoBancos catalogo;
    private IReadOnlyList<SucursalBancoDto> delBanco = [];

    public BancoChequeViewModel(CatalogoBancos catalogo, ChequeDto? cheque = null)
    {
        this.catalogo = catalogo;
        if (cheque is not null)
        {
            (numero, banco) = (cheque.Numero, CatalogoBancos.Texto(cheque.Datos.CodigoBanco, cheque.Banco));
            sucursal = CatalogoBancos.Texto(cheque.Datos.CodigoSucursal, cheque.Datos.Sucursal);
        }

        catalogo.Cambio += () => _ = TraerSucursalesAsync();
        _ = TraerSucursalesAsync();
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FaltaBanco), nameof(FaltaSucursal), nameof(TextoFalta))]
    private string banco = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FaltaSucursal), nameof(TextoFalta))]
    private string sucursal = "";

    [ObservableProperty]
    private string numero = "";

    public IReadOnlyList<string> Bancos => catalogo.Bancos.Select(b => CatalogoBancos.Texto(b.Codigo, b.Nombre)).ToList();

    public IReadOnlyList<string> Sucursales => delBanco.Select(s => CatalogoBancos.Texto(s.Codigo, s.Nombre)).ToList();

    private ItemTablaDto? BancoElegido => catalogo.Banco(Banco);

    private SucursalBancoDto? SucursalElegida => CatalogoBancos.Igual(delBanco, Sucursal, s => s.Codigo, s => s.Nombre);

    public string NombreBanco => BancoElegido?.Nombre ?? Partir(Banco).Nombre ?? Banco?.Trim() ?? "";

    public string? CodigoBanco => BancoElegido is { } b ? b.Codigo : Partir(Banco).Codigo;

    public string? NombreSucursal => SucursalElegida?.Nombre ?? Partir(Sucursal).Nombre;

    public string? CodigoSucursal => SucursalElegida?.Codigo ?? Partir(Sucursal).Codigo;

    /// <summary>"043 - Centro", "043" o "Centro".</summary>
    private static (string? Codigo, string? Nombre) Partir(string? texto)
    {
        var t = texto?.Trim() ?? "";
        var partes = t.Split(" - ", 2);
        return NumeroCheque.Codigo(partes[0]) is { } codigo ? (codigo, partes.Length > 1 ? partes[1].Trim() : null) : (null, t.Length == 0 ? null : t);
    }

    // ---------- Buscar ----------

    private int pedido;
    private Guid? bancoDeLaLista;

    partial void OnBancoChanged(string value) => _ = TraerSucursalesAsync();

    private async Task TraerSucursalesAsync()
    {
        var este = ++pedido;
        OnPropertyChanged(nameof(Bancos));
        var elegido = BancoElegido?.Id;
        var nuevas = elegido is { } id ? await catalogo.SucursalesAsync(id) : [];
        if (este != pedido)
        {
            return; // Se cambió de banco mientras tanto.
        }

        // Al pasar a otro banco, la sucursal del anterior ya no vale.
        if (bancoDeLaLista is not null && elegido is not null && elegido != bancoDeLaLista)
        {
            Sucursal = "";
        }

        bancoDeLaLista = elegido ?? bancoDeLaLista;
        delBanco = nuevas;
        OnPropertyChanged(nameof(Sucursales));
        if (NumeroCheque.Codigo(Sucursal) is not null && SucursalElegida is { } s)
        {
            Sucursal = CatalogoBancos.Texto(s.Codigo, s.Nombre);
        }

        Avisar();
    }

    /// <summary>Con las 14 cifras se cargan el banco, la sucursal y el número.</summary>
    partial void OnNumeroChanged(string value)
    {
        if (NumeroCheque.Leer(value) is not { Banco: { } b } n)
        {
            return;
        }

        bancoDeLaLista = null;
        Sucursal = n.Sucursal!;
        Banco = catalogo.Banco(b) is { } conocido ? CatalogoBancos.Texto(conocido.Codigo, conocido.Nombre) : b;
        Numero = n.Numero;
    }

    /// <summary>Con qué se completa lo escrito en el banco o en la sucursal. null: no hay ninguna opción.</summary>
    public string? Sugerir(bool enSucursal, string? texto) => enSucursal
        ? CatalogoBancos.Mejor(delBanco, texto, s => s.Codigo, s => s.Nombre) is { } s ? CatalogoBancos.Texto(s.Codigo, s.Nombre) : null
        : catalogo.MejorBanco(texto) is { } b ? CatalogoBancos.Texto(b.Codigo, b.Nombre) : null;

    // ---------- Agregar el que falta ----------

    /// <summary>Se escribió algo que no coincide con ninguno. Mientras se escribe uno que sí está, no avisa.</summary>
    public bool FaltaBanco => catalogo.Bancos.Count > 0 && !string.IsNullOrWhiteSpace(Banco) && catalogo.MejorBanco(Banco) is null;

    public bool FaltaSucursal => !FaltaBanco && BancoElegido is not null && !string.IsNullOrWhiteSpace(Sucursal)
        && CatalogoBancos.Mejor(delBanco, Sucursal, s => s.Codigo, s => s.Nombre) is null;

    public string? TextoFalta => Agregando ? null
        : FaltaBanco ? $"El banco \"{Banco.Trim()}\" no está cargado."
        : FaltaSucursal ? $"La sucursal \"{Sucursal.Trim()}\" no está cargada en {BancoElegido!.Nombre}."
        : null;

    private void Avisar()
    {
        OnPropertyChanged(nameof(FaltaBanco));
        OnPropertyChanged(nameof(FaltaSucursal));
        OnPropertyChanged(nameof(TextoFalta));
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoFalta))]
    private bool agregando;

    [ObservableProperty]
    private bool bancoFijo;

    [ObservableProperty]
    private string nuevoCodigoBanco = "";

    [ObservableProperty]
    private string nuevoBanco = "";

    [ObservableProperty]
    private string nuevoCodigoSucursal = "";

    [ObservableProperty]
    private string nuevaSucursal = "";

    [ObservableProperty]
    private string? errorAgregar;

    [RelayCommand]
    public void PedirAgregar()
    {
        BancoFijo = BancoElegido?.Codigo is not null;
        (NuevoCodigoBanco, NuevoBanco) = (CodigoBanco ?? "", BancoElegido?.Nombre ?? Partir(Banco).Nombre ?? "");
        (NuevoCodigoSucursal, NuevaSucursal) = (CodigoSucursal ?? "", NombreSucursal ?? "");
        ErrorAgregar = null;
        Agregando = true;
    }

    [RelayCommand]
    public void CancelarAgregar() => Agregando = false;

    [RelayCommand]
    public async Task AgregarAsync()
    {
        var r = await catalogo.AgregarAsync(new AgregarBancoDto(NuevoCodigoBanco, NuevoBanco, NuevoCodigoSucursal, NuevaSucursal));
        ErrorAgregar = r.Error;
        if (r.Valor is not { } agregado)
        {
            return;
        }

        Banco = CatalogoBancos.Texto(agregado.Banco.Codigo, agregado.Banco.Nombre);
        if (agregado.Sucursal is { } s)
        {
            Sucursal = CatalogoBancos.Texto(s.Codigo, s.Nombre);
        }

        await TraerSucursalesAsync();
        Agregando = false;
    }
}
