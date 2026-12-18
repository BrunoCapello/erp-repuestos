namespace ErpRepuestos.Domain.Seguridad;

/// <summary>
/// Catálogo de permisos. Un rol tiene una lista de estos códigos; el cliente oculta
/// lo que el rol no permite y la API lo vuelve a validar.
/// </summary>
public static class Permisos
{
    public const string ConfiguracionUsuarios = "configuracion.usuarios";
    public const string ConfiguracionRoles = "configuracion.roles";
    public const string ConfiguracionEmpresa = "configuracion.empresa";
    public const string ConfiguracionAuditoria = "configuracion.auditoria";

    public const string ArticulosVer = "articulos.ver";
    public const string ArticulosEditar = "articulos.editar";
    public const string ClientesVer = "clientes.ver";
    public const string ClientesEditar = "clientes.editar";

    public const string VentasConsultar = "ventas.consultar";
    public const string PresupuestosCrear = "presupuestos.crear";
    public const string PedidosCrear = "pedidos.crear";
    public const string RemitosCrear = "remitos.crear";
    public const string FacturasCrear = "facturas.crear";

    public const string StockAjustar = "stock.ajustar";

    /// <summary>Todos los permisos, para armar la pantalla de roles.</summary>
    public static IReadOnlyList<string> Todos { get; } =
    [
        ConfiguracionUsuarios, ConfiguracionRoles, ConfiguracionEmpresa, ConfiguracionAuditoria,
        ArticulosVer, ArticulosEditar, ClientesVer, ClientesEditar,
        VentasConsultar, PresupuestosCrear, PedidosCrear, RemitosCrear, FacturasCrear,
        StockAjustar,
    ];
}
