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
    public const string ArticulosCostos = "articulos.costos";
    public const string ArticulosEditar = "articulos.editar";
    public const string ArticulosUbicacion = "articulos.ubicacion";
    public const string ArticulosPrecios = "articulos.precios";
    public const string ArticulosClasificaciones = "articulos.clasificaciones";
    public const string ArticulosEtiquetas = "articulos.etiquetas";
    public const string ClientesVer = "clientes.ver";
    public const string ClientesEditar = "clientes.editar";

    public const string VentasConsultar = "ventas.consultar";
    public const string PresupuestosCrear = "presupuestos.crear";
    public const string PedidosCrear = "pedidos.crear";
    public const string RemitosCrear = "remitos.crear";
    public const string FacturasCrear = "facturas.crear";

    public const string StockAjustar = "stock.ajustar";

    public const string ProveedoresVer = "proveedores.ver";
    public const string ProveedoresEditar = "proveedores.editar";
    public const string ComprasOrdenes = "compras.ordenes";
    public const string ComprasComprobantes = "compras.comprobantes";
    public const string ComprasPagos = "compras.pagos";
    public const string ComprasLibroIva = "compras.libro-iva";

    public const string ChequesTerceros = "cheques.terceros";
    public const string ChequesPropios = "cheques.propios";
    public const string BancosMovimientos = "bancos.movimientos";
    public const string BancosCuentas = "bancos.cuentas";
    public const string CajaDiaria = "caja.diaria";

    /// <summary>Los de compras: cualquiera de ellos alcanza para buscar un proveedor o ver un comprobante recibido.</summary>
    public static readonly string[] DeCompras = [ProveedoresVer, ProveedoresEditar, ComprasOrdenes, ComprasComprobantes, ComprasPagos];

    /// <summary>Los que dejan cambiar algo de la ficha de un artículo. Cada uno, su parte.</summary>
    public static readonly string[] DeFichaArticulo = [ArticulosEditar, ArticulosUbicacion, ArticulosPrecios];

    /// <summary>Con cualquiera se ven los costos y los porcentajes de ganancia: quien los modifica tiene que verlos.</summary>
    public static readonly string[] DeCostos = [ArticulosCostos, ArticulosPrecios];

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
        new(ArticulosCostos, "Stock", "Ver costos y porcentajes de ganancia"),
        new(ArticulosEditar, "Stock", "Dar de alta y modificar artículos"),
        new(ArticulosUbicacion, "Stock", "Modificar la ubicación"),
        new(ArticulosPrecios, "Stock", "Modificar costos y precios"),
        new(ArticulosClasificaciones, "Stock", "Modificar marcas, rubros y familias"),
        new(ArticulosEtiquetas, "Stock", "Imprimir etiquetas"),
        new(StockAjustar, "Stock", "Hacer ajustes de stock"),
        new(ProveedoresVer, "Compras", "Ver proveedores"),
        new(ProveedoresEditar, "Compras", "Dar de alta y modificar proveedores"),
        new(ComprasOrdenes, "Compras", "Hacer órdenes de compra"),
        new(ComprasComprobantes, "Compras", "Cargar facturas y notas de proveedores"),
        new(ComprasPagos, "Compras", "Ver cuentas de proveedores y pagarles"),
        new(ComprasLibroIva, "Compras", "Ver el libro IVA compras"),
        new(ChequesTerceros, "Bancos y cheques", "Manejar los cheques de clientes"),
        new(ChequesPropios, "Bancos y cheques", "Emitir y controlar cheques propios"),
        new(BancosMovimientos, "Bancos y cheques", "Ver y cargar movimientos bancarios"),
        new(BancosCuentas, "Bancos y cheques", "Modificar cuentas bancarias y chequeras"),
        new(CajaDiaria, "Bancos y cheques", "Ver y cargar la caja diaria"),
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
