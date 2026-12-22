using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Domain.Seguridad;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Una pantalla que se puede abrir desde el menú.</summary>
public sealed record OpcionMenu(string Titulo, ICommand Comando);

/// <summary>
/// Botón grande de la barra de un módulo (ícono + texto). Si tiene una sola opción la abre directo;
/// si tiene varias, despliega su submenú.
/// </summary>
public sealed record GrupoMenu(string Titulo, string Icono, IReadOnlyList<OpcionMenu> Opciones)
{
    public bool AccesoDirecto => Opciones.Count == 1;

    public bool TieneSubmenu => Opciones.Count > 1;

    public ICommand? Comando => AccesoDirecto ? Opciones[0].Comando : null;
}

/// <summary>Pestaña superior del menú (Ventas, Compras...). Al elegirla, la barra muestra sus grupos.</summary>
public sealed record ModuloMenu(string Titulo, string Icono, IReadOnlyList<GrupoMenu> Grupos);

/// <summary>
/// Arma el menú según los permisos de la sesión: una opción sin permiso no se muestra,
/// un grupo sin opciones tampoco, y un módulo sin grupos desaparece.
/// </summary>
public static class MenuModulos
{
    public static IReadOnlyList<ModuloMenu> Armar(Sesion sesion, Action<string> abrir)
    {
        // (título, permiso que hace falta para verla)
        var definicion = new (string Modulo, string IconoModulo, (string Grupo, string Icono, (string Titulo, string Permiso)[] Opciones)[] Grupos)[]
        {
            ("Ventas", "Icono.Ventas",
            [
                ("Facturas", "Icono.Facturas",
                [
                    (Titulos.Factura, Permisos.FacturasCrear),
                    (Titulos.NotaCredito, Permisos.FacturasCrear),
                    (Titulos.NotaDebito, Permisos.FacturasCrear),
                    (Titulos.ComprobantesEmitidos, Permisos.FacturasCrear),
                ]),
                ("Pedidos", "Icono.Pedidos",
                [
                    (Titulos.Presupuesto, Permisos.PresupuestosCrear),
                    (Titulos.NotaPedido, Permisos.PedidosCrear),
                    ("Pedidos web", Permisos.PedidosCrear),
                    (Titulos.PlanillaPedidos, Permisos.PedidosCrear),
                ]),
                ("Remitos", "Icono.Remitos",
                [
                    (Titulos.Remito, Permisos.RemitosCrear),
                    (Titulos.RemitosSinFacturar, Permisos.RemitosCrear),
                ]),
                ("Clientes", "Icono.Clientes",
                [
                    ("Clientes", Permisos.ClientesVer),
                    (Titulos.CuentaCorriente, Permisos.ClientesVer),
                    (Titulos.MovimientosCuenta, Permisos.ClientesVer),
                    (Titulos.DeudasClientes, Permisos.ClientesVer),
                    (Titulos.PlanillaCobros, Permisos.ClientesVer),
                ]),
                ("Consulta de ventas", "Icono.ConsultaVentas", [(Titulos.ConsultaVentas, Permisos.VentasConsultar)]),
                (Titulos.LibroIvaVentas, "Icono.Listados", [(Titulos.LibroIvaVentas, Permisos.VentasConsultar)]),
            ]),
            ("Compras", "Icono.Compras",
            [
                ("Comprobantes", "Icono.Facturas",
                [
                    (Titulos.FacturaProveedor, Permisos.ComprasGestionar),
                    (Titulos.NotaCreditoProveedor, Permisos.ComprasGestionar),
                    (Titulos.NotaDebitoProveedor, Permisos.ComprasGestionar),
                    (Titulos.ComprobantesRecibidos, Permisos.ComprasGestionar),
                ]),
                ("Órdenes de compra", "Icono.Pedidos",
                [
                    (Titulos.GenerarOrden, Permisos.ComprasGestionar),
                    (Titulos.OrdenCompra, Permisos.ComprasGestionar),
                    (Titulos.OrdenesCompra, Permisos.ComprasGestionar),
                ]),
                ("Proveedores", "Icono.Proveedores",
                [
                    (Titulos.Proveedores, Permisos.ComprasGestionar),
                    (Titulos.MovimientosProveedor, Permisos.ComprasGestionar),
                    (Titulos.DeudasProveedores, Permisos.ComprasGestionar),
                ]),
                ("Pagos", "Icono.Pagos",
                [
                    (Titulos.CuentaProveedores, Permisos.ComprasGestionar),
                    (Titulos.PlanillaPagos, Permisos.ComprasGestionar),
                ]),
                (Titulos.LibroIvaCompras, "Icono.Listados", [(Titulos.LibroIvaCompras, Permisos.ComprasGestionar)]),
            ]),
            ("Bancos y cheques", "Icono.Bancos",
            [
                ("Cheques", "Icono.Cheques",
                [
                    (Titulos.CarteraCheques, Permisos.BancosGestionar),
                    (Titulos.ChequesRechazados, Permisos.BancosGestionar),
                    (Titulos.ChequesPropios, Permisos.BancosGestionar),
                ]),
                ("Bancos", "Icono.Bancos",
                [
                    (Titulos.MovimientosBancarios, Permisos.BancosGestionar),
                    (Titulos.CuentasBancarias, Permisos.BancosGestionar),
                ]),
                (Titulos.CajaDiaria, "Icono.Caja", [(Titulos.CajaDiaria, Permisos.BancosGestionar)]),
            ]),
            ("Stock", "Icono.Stock",
            [
                ("Artículos", "Icono.Stock",
                [
                    (Titulos.Articulos, Permisos.ArticulosVer),
                    (Titulos.Clasificaciones, Permisos.ArticulosEditar),
                    (Titulos.ListasPrecios, Permisos.ArticulosVer),
                    (Titulos.ActualizacionCostos, Permisos.ArticulosEditar),
                ]),
                ("Movimientos", "Icono.Movimientos",
                [
                    (Titulos.ConsultaStock, Permisos.ArticulosVer),
                    (Titulos.AjustesStock, Permisos.StockAjustar),
                ]),
                (Titulos.Etiquetas, "Icono.Etiquetas", [(Titulos.Etiquetas, Permisos.ArticulosEditar)]),
            ]),
            ("Configuración", "Icono.Configuracion",
            [
                ("Seguridad", "Icono.Roles",
                [
                    (Titulos.Usuarios, Permisos.ConfiguracionUsuarios),
                    (Titulos.Roles, Permisos.ConfiguracionRoles),
                    (Titulos.Auditoria, Permisos.ConfiguracionAuditoria),
                ]),
                ("Empresa", "Icono.Deposito",
                [
                    (Titulos.Empresa, Permisos.ConfiguracionEmpresa),
                    (Titulos.Depositos, Permisos.ConfiguracionEmpresa),
                    (Titulos.PuntosVenta, Permisos.ConfiguracionEmpresa),
                    (Titulos.Cotizacion, Permisos.ConfiguracionEmpresa),
                    (Titulos.Tablas, Permisos.ConfiguracionEmpresa),
                    (Titulos.ClavesModo, Permisos.ConfiguracionEmpresa),
                ]),
            ]),
        };

        var modulos = new List<ModuloMenu>();
        foreach (var (modulo, iconoModulo, grupos) in definicion)
        {
            var gruposVisibles = new List<GrupoMenu>();
            foreach (var (grupo, icono, opciones) in grupos)
            {
                var visibles = opciones
                    .Where(o => sesion.TienePermiso(o.Permiso))
                    .Select(o => new OpcionMenu(o.Titulo, new RelayCommand(() => abrir(o.Titulo))))
                    .ToList();
                if (visibles.Count > 0)
                {
                    gruposVisibles.Add(new GrupoMenu(grupo, icono, visibles));
                }
            }

            if (gruposVisibles.Count > 0)
            {
                modulos.Add(new ModuloMenu(modulo, iconoModulo, gruposVisibles));
            }
        }

        return modulos;
    }
}
