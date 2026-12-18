namespace ErpRepuestos.Domain.Seguridad;

/// <summary>
/// Roles que se crean con la instalación. El administrador puede crear otros.
/// </summary>
public static class RolesPredefinidos
{
    public const string Administrador = "Administrador";
    public const string Vendedor = "Vendedor";

    /// <summary>Solo consulta: ve totales e informes de ventas, no puede crear comprobantes.</summary>
    public const string Consulta = "Consulta";

    public static IReadOnlyDictionary<string, IReadOnlyList<string>> PermisosIniciales { get; } =
        new Dictionary<string, IReadOnlyList<string>>
        {
            [Administrador] = Permisos.Todos,
            [Vendedor] =
            [
                Permisos.ArticulosVer, Permisos.ClientesVer, Permisos.ClientesEditar,
                Permisos.VentasConsultar, Permisos.PresupuestosCrear, Permisos.PedidosCrear,
                Permisos.RemitosCrear, Permisos.FacturasCrear,
            ],
            [Consulta] = [Permisos.ArticulosVer, Permisos.ClientesVer, Permisos.VentasConsultar],
        };
}
