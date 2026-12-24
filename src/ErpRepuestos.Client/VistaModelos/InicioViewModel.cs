using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Configuracion;

namespace ErpRepuestos.Client.VistaModelos;

/// <param name="Urgente">Ya está vencido o es para hoy.</param>
public sealed record TarjetaAviso(string Titulo, string Valor, string Detalle, bool Urgente, IRelayCommand Abrir);

/// <summary>Primera pestaña: qué vence, qué falta y qué está pendiente. Cada tarjeta abre su pantalla.</summary>
public sealed partial class InicioViewModel(IApiEmpresa api, Action<string> abrir) : PestanaViewModel(Titulos.Inicio, "")
{
    private int ultimaCarga;

    private IApiEmpresa api = api;

    /// <summary>Los avisos son los del modo en el que se está.</summary>
    public void UsarApi(IApiEmpresa nueva) => api = nueva;

    public ObservableCollection<TarjetaAviso> Avisos { get; } = [];

    [ObservableProperty]
    private string? error;

    [ObservableProperty]
    private bool sinPendientes;

    /// <summary>Al entrar, al volver a la pestaña y al cambiar de modo.</summary>
    [RelayCommand]
    public async Task ActualizarAsync()
    {
        var carga = ++ultimaCarga;
        var r = await api.AvisosInicioAsync();
        if (carga != ultimaCarga)
        {
            return;
        }

        Error = r.Error;
        Avisos.Clear();
        foreach (var a in r.Valor ?? [])
        {
            if (Tarjeta(a) is { } tarjeta)
            {
                Avisos.Add(tarjeta);
            }
        }

        SinPendientes = r.Correcto && r.Valor!.All(a => a.Clave == "Cotizacion");
    }

    private TarjetaAviso? Tarjeta(AvisoInicioDto a)
    {
        var importe = $"$ {a.Importe:N2}";
        string Cuantos(string uno, string varios) => $"{a.Cantidad} {(a.Cantidad == 1 ? uno : varios)}";
        TarjetaAviso Nueva(string titulo, string valor, string detalle, string pantalla, bool urgente = false) =>
            new(titulo, valor, detalle, urgente, new RelayCommand(() => abrir(pantalla)));
        return a.Clave switch
        {
            "Cotizacion" => Nueva("Dólar", importe, $"Desde el {a.Fecha?.ToLocalTime():dd/MM/yyyy}", Titulos.Cotizacion),
            "PedidosPendientes" => Nueva("Notas de pedido", a.Cantidad.ToString(), "sin facturar", Titulos.PlanillaPedidos),
            "RemitosSinFacturar" => Nueva("Remitos", a.Cantidad.ToString(), "sin facturar", Titulos.RemitosSinFacturar),
            "DeudaVencida" => Nueva("Clientes con deuda vencida", importe, Cuantos("cliente", "clientes"), Titulos.DeudasClientes, true),
            "DeudaPorVencer" => Nueva("Facturas por vencer", importe, $"{Cuantos("cliente", "clientes")} · vencen en 7 días o menos", Titulos.DeudasClientes),
            "PagosVencidos" => Nueva("Vencido con proveedores", importe, Cuantos("proveedor", "proveedores"), Titulos.DeudasProveedores, true),
            "OrdenesPendientes" => Nueva("Órdenes de compra", a.Cantidad.ToString(), "esperan mercadería", Titulos.OrdenesCompra),
            "Faltantes" => Nueva("Artículos para reponer", a.Cantidad.ToString(), "bajo el mínimo o pedidos sin stock", Titulos.OrdenCompra),
            "ChequesParaDepositar" => Nueva("Cheques para depositar", importe, Cuantos("cheque en fecha", "cheques en fecha"), Titulos.CarteraCheques, true),
            "ChequesPorDebitarse" => Nueva("Cheques propios por debitarse", importe, $"{Cuantos("cheque", "cheques")} hasta dentro de 7 días", Titulos.ChequesPropios),
            "Backup" => Nueva("Backup", a.Fecha is null ? "Falta" : a.Cantidad >= 1 ? $"Hace {Cuantos("día", "días")}" : "Con error",
                a.Fecha is null ? "no hay ninguna copia de la base" : $"el último es del {a.Fecha.Value.ToLocalTime():dd/MM/yyyy}", Titulos.Backups, true),
            "SinCae" => Nueva("Facturas sin CAE", a.Cantidad.ToString(), "esperan que ARCA las autorice", Titulos.Arca, true),
            _ => null, // un aviso de un servidor más nuevo que este cliente
        };
    }
}
