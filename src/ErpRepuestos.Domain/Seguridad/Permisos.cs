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

    public const string ComprasGestionar = "compras.gestionar";
    public const string BancosGestionar = "bancos.gestionar";

    /// <summary>
    /// Catálogo con módulo y descripción de cada permiso, en el orden en que se muestran en la pantalla de roles.
    /// </summary>
    public static IReadOnlyList<PermisoInfo> Catalogo { get; } =
    [
        new(VentasConsultar, "Ventas", "Consultar ventas y totales (Ctrl+F10)"),
        new(PresupuestosCrear, "Ventas", "Hacer presupuestos"),
        new(PedidosCrear, "Ventas", "Hacer notas de pedido"),
        new(RemitosCrear, "Ventas", "Hacer remitos"),
        new(FacturasCrear, "Ventas", "Facturar y hacer notas de crédito y débito"),
        new(ClientesVer, "Clientes", "Ver clientes y cuentas corrientes"),
        new(ClientesEditar, "Clientes", "Dar de alta y modificar clientes"),
        new(ArticulosVer, "Stock", "Ver artículos y stock"),
        new(ArticulosEditar, "Stock", "Modificar artículos, precios y etiquetas"),
        new(StockAjustar, "Stock", "Hacer ajustes de stock"),
        new(ComprasGestionar, "Compras", "Cargar comprobantes de proveedores y pagos"),
        new(BancosGestionar, "Bancos y cheques", "Manejar cheques, bancos y caja"),
        new(ConfiguracionUsuarios, "Configuración", "Administrar usuarios"),
        new(ConfiguracionRoles, "Configuración", "Administrar roles y permisos"),
        new(ConfiguracionEmpresa, "Configuración", "Datos de la empresa, depósitos y puntos de venta"),
        new(ConfiguracionAuditoria, "Configuración", "Ver la auditoría"),
    ];

    /// <summary>Todos los códigos de permiso.</summary>
    public static IReadOnlyList<string> Todos { get; } = Catalogo.Select(p => p.Codigo).ToList();
}

/// <summary>Un permiso con el módulo al que pertenece y una descripción para mostrar.</summary>
public sealed record PermisoInfo(string Codigo, string Modulo, string Descripcion);
