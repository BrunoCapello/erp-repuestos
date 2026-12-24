using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Configuracion;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>El certificado de ARCA, la prueba de conexión, la numeración y los comprobantes que esperan el CAE.</summary>
public sealed partial class ArcaViewModel(IApiEmpresa api) : PestanaViewModel(Titulos.Arca, "Certificado de ARCA y CAE de las facturas.")
{
    /// <summary>El de pruebas sirve para ver que todo ande sin emitir nada.</summary>
    public IReadOnlyList<OpcionTexto> Ambientes { get; } = [new("Produccion", "Real"), new("Homologacion", "De pruebas (no vale)")];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EsReal), nameof(TextoCertificado))]
    private OpcionTexto ambiente = new("Produccion", "Real");

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoCertificado), nameof(TextoEstado), nameof(Pide), nameof(PuedeActivar), nameof(HayPendientes), nameof(TextoEmpresa))]
    private EstadoArcaDto? estado;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CargarCommand))]
    [NotifyPropertyChangedFor(nameof(NombreCertificado))]
    private (string Nombre, byte[] Bytes)? certificado;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NombreClave))]
    private (string Nombre, byte[] Bytes)? clave;

    [ObservableProperty]
    private string contrasena = "";

    [ObservableProperty]
    private string? error;

    [ObservableProperty]
    private string? mensaje;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Libre))]
    private bool ocupado;

    public ObservableCollection<NumeracionArcaDto> Numeraciones { get; } = [];

    public bool Libre => !Ocupado;

    public bool EsReal => Ambiente.Valor == "Produccion";

    public bool Pide => Estado?.PideCae == true;

    public bool PuedeActivar => Estado is { PideCae: false };

    public bool HayPendientes => Estado?.Pendientes.Count > 0;

    public string NombreCertificado => Certificado?.Nombre ?? "";

    public string NombreClave => Clave?.Nombre ?? "";

    public string TextoEstado => Estado is null ? "" : Pide
        ? "Activada: las facturas, notas de crédito y de débito salen con CAE."
        : "Desactivada: las facturas salen sin CAE y dicen \"no válido como factura\".";

    public string TextoEmpresa => Estado is not { } e ? "" : e.Cuit is null
        ? "Falta el CUIT: cargalo en Datos de la empresa."
        : $"CUIT {Impresion.ArmadorImpresos.FormatoCuit(e.Cuit)}  ·  Punto de venta {e.PuntoVenta}";

    public string TextoCertificado => (EsReal ? Estado?.Produccion : Estado?.Homologacion) switch
    {
        null => "No hay ningún certificado cargado.",
        { Vence: null } => "Pedido creado: subilo a ARCA y cargá acá el certificado que te da.",
        { } c => $"Certificado \"{c.Titular}\", vence el {c.Vence:dd/MM/yyyy}.",
    };

    public async Task IniciarAsync() => await HacerAsync(api.ArcaAsync, e => Estado = e);

    partial void OnAmbienteChanged(OpcionTexto value)
    {
        (Certificado, Clave, Contrasena, Error, Mensaje) = (null, null, "", null, null);
        Numeraciones.Clear();
    }

    /// <summary>El texto del pedido, para que la vista lo guarde donde elija el usuario.</summary>
    public async Task<PedidoCertificadoDto?> CrearPedidoAsync()
    {
        PedidoCertificadoDto? pedido = null;
        await HacerAsync(() => api.PedirCertificadoArcaAsync(Ambiente.Valor), p => pedido = p);
        if (pedido is not null && await api.ArcaAsync() is { Valor: { } nuevo })
        {
            Estado = nuevo;
        }

        return pedido;
    }

    private bool HayCertificado => Certificado is not null;

    [RelayCommand(CanExecute = nameof(HayCertificado))]
    private Task CargarAsync() => HacerAsync(
        () => api.CargarCertificadoArcaAsync(Ambiente.Valor, new CargarCertificadoDto(Certificado!.Value.Bytes, Clave?.Bytes, Contrasena.Length == 0 ? null : Contrasena)),
        e =>
        {
            Estado = e;
            (Certificado, Clave, Contrasena) = (null, null, "");
            Mensaje = "Certificado cargado. Ya se puede probar la conexión.";
        });

    [RelayCommand]
    private Task ProbarAsync() => HacerAsync(() => api.ProbarArcaAsync(Ambiente.Valor), Mostrar);

    [RelayCommand]
    private Task FacturaDePruebaAsync() => HacerAsync(api.FacturaDePruebaArcaAsync, Mostrar);

    [RelayCommand]
    private Task SeguirNumeracionAsync() => HacerAsync(api.SeguirNumeracionArcaAsync, Mostrar);

    [RelayCommand]
    private Task ActivarAsync() => HacerAsync(() => api.ActivarArcaAsync(true), e => (Estado, Mensaje) = (e, "Activada. La próxima factura sale con CAE."));

    [RelayCommand]
    private Task DesactivarAsync() => HacerAsync(() => api.ActivarArcaAsync(false), e => (Estado, Mensaje) = (e, "Desactivada."));

    [RelayCommand]
    private Task PedirPendientesAsync() => HacerAsync(api.PedirCaePendientesAsync, e =>
    {
        Estado = e;
        (Error, Mensaje) = HayPendientes ? ("Todavía hay comprobantes sin CAE: el motivo está en la lista.", null) : ((string?)null, "Todos tienen CAE.");
    });

    private void Mostrar(PruebaArcaDto p)
    {
        Mensaje = p.Mensaje;
        Numeraciones.Clear();
        foreach (var n in p.Numeraciones)
        {
            Numeraciones.Add(n);
        }

        // En el de pruebas la numeración es otra: no se compara.
        if (EsReal && p.Numeraciones.Any(n => !n.Coincide))
        {
            (Mensaje, Error) = (null, p.Mensaje + " Pero la numeración no coincide: antes de activar, tocá \"Seguir la numeración de ARCA\".");
        }
    }

    private async Task HacerAsync<T>(Func<Task<ResultadoApi<T>>> pedido, Action<T> alSalirBien)
        where T : class
    {
        (Error, Mensaje, Ocupado) = (null, null, true);
        try
        {
            var r = await pedido();
            Error = r.Error;
            if (r.Valor is { } valor)
            {
                alSalirBien(valor);
            }
        }
        finally
        {
            Ocupado = false;
        }
    }
}
