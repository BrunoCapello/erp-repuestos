using ErpRepuestos.Contratos.Configuracion;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Impresion;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Domain.Compras;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Domain.Ventas;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>
/// Ventana principal: menú en la barra superior y pantallas en pestañas.
/// Si una pantalla ya está abierta, se selecciona en vez de abrirla de nuevo.
/// El menú (módulos arriba, botones grandes con submenú abajo) se arma según los permisos.
/// </summary>
public partial class VentanaPrincipalViewModel : ObservableObject
{
    private IApiUsuarios apiUsuarios;
    private IApiRoles apiRoles;
    private IApiAuditoria apiAuditoria;
    private IApiArticulos apiArticulos;
    private IClienteApi? apiSesion;
    private IApiStock? apiStock;
    private IApiClientes? apiClientes;
    private IApiVentas? apiVentas;
    private ICuentas? cuentasClientes;
    private IApiFondos? apiFondos;
    private IApiCompras? apiCompras;
    private ICuentas? cuentasProveedores;
    private IApiEmpresa? apiEmpresa;
    private readonly IImpresora impresora;

    /// <summary>La conexión de cada modo en el que se entró: las pantallas de un modo siguen andando aunque se pase a otro.</summary>
    private readonly Dictionary<ModoTrabajo, ClienteApi> conexiones = [];

    /// <summary>Lo que se abre después de cambiar de modo (ej. elegir "Nota de pedido" estando en negro).</summary>
    private string? abrirAlCambiarModo;

    /// <param name="apiSesion">Para cambiar la clave propia; sin ella el botón no se muestra.</param>
    /// <param name="apiStock">Para las pantallas de stock; sin ella quedan "en construcción".</param>
    /// <param name="apiClientes">Para el maestro de clientes; sin ella queda "en construcción".</param>
    /// <param name="apiVentas">Para facturar, hacer presupuestos y cambiar de modo (Ctrl+2).</param>
    public VentanaPrincipalViewModel(
        Sesion sesion, IApiUsuarios apiUsuarios, IApiRoles apiRoles, IApiAuditoria apiAuditoria, IApiArticulos apiArticulos,
        IClienteApi? apiSesion = null, IApiStock? apiStock = null, IApiClientes? apiClientes = null, IApiVentas? apiVentas = null,
        ICuentas? cuentasClientes = null, IApiFondos? apiFondos = null, IApiCompras? apiCompras = null,
        ICuentas? cuentasProveedores = null, IApiEmpresa? apiEmpresa = null, IImpresora? impresora = null)
    {
        this.apiVentas = apiVentas;
        this.cuentasClientes = cuentasClientes;
        this.apiFondos = apiFondos;
        this.apiCompras = apiCompras;
        this.cuentasProveedores = cuentasProveedores;
        this.apiEmpresa = apiEmpresa;
        this.impresora = impresora ?? new Impresora();
        Pestanas.CollectionChanged += (_, e) =>
        {
            foreach (PestanaViewModel nueva in e.NewItems ?? Array.Empty<PestanaViewModel>())
            {
                nueva.ImpresionPedida += AbrirImpresion;
                nueva.DocumentoPedido += AbrirImpresion;
            }
        };
        modo = Enum.TryParse<ModoTrabajo>(sesion.Modo, out var m) ? m : ModoTrabajo.Blanco;
        this.apiClientes = apiClientes;
        this.apiStock = apiStock;
        this.apiSesion = apiSesion;
        this.apiAuditoria = apiAuditoria;
        this.apiArticulos = apiArticulos;
        Sesion = sesion;
        this.apiUsuarios = apiUsuarios;
        this.apiRoles = apiRoles;
        Modulos = MenuModulos.Armar(sesion, titulo => Abrir(titulo));
        ModuloSeleccionado = Modulos.FirstOrDefault();
        var inicio = apiEmpresa is null ? new PestanaViewModel(Titulos.Inicio, "") : new InicioViewModel(apiEmpresa, AbrirSiPuede);
        Pestanas.Add(inicio);
        PestanaSeleccionada = inicio;
        if (apiVentas is ClienteApi conexion)
        {
            conexiones[modo] = conexion;
        }
    }

    /// <summary>Se dispara al elegir "Cerrar sesión".</summary>
    public event Action? SesionCerrada;

    public Sesion Sesion { get; }

    private bool VeCostos => Permisos.DeCostos.Any(Sesion.TienePermiso);

    public string Titulo => $"ERP Repuestos — {Sesion.NombreCompleto}";

    /// <summary>Pestañas superiores del menú, ya filtradas por permisos.</summary>
    public IReadOnlyList<ModuloMenu> Modulos { get; }

    [ObservableProperty]
    private ModuloMenu? moduloSeleccionado;

    public bool PuedeCambiarClave => apiSesion is not null;

    public bool PuedeConsultarVentas => Sesion.TienePermiso(Permisos.VentasConsultar);

    public ObservableCollection<PestanaViewModel> Pestanas { get; } = [];

    [ObservableProperty]
    private PestanaViewModel? pestanaSeleccionada;

    /// <summary>El menú ya está filtrado por permisos: si no está ahí, no se abre (ej. la cotización, que todos ven pero no todos cambian).</summary>
    private void AbrirSiPuede(string titulo)
    {
        if (Modulos.Any(m => m.Grupos.Any(g => g.Opciones.Any(o => o.Titulo == titulo))))
        {
            Abrir(titulo);
        }
    }

    /// <summary>
    /// El modo acompaña a la pestaña: una pantalla de presupuestos es de negro aunque se la haya dejado abierta desde blanco.
    /// Al volver a Inicio o a la planilla de pedidos, los datos pueden haber cambiado por lo que se hizo en las otras pestañas.
    /// </summary>
    partial void OnPestanaSeleccionadaChanged(PestanaViewModel? value)
    {
        if (value?.ModoPropio is { } propio && propio != Modo)
        {
            Usar(propio);
        }

        if (value is InicioViewModel inicio)
        {
            _ = inicio.ActualizarAsync();
        }
        else if (value is PlanillaPedidosViewModel { Abierta: false } planilla)
        {
            _ = planilla.BuscarAsync();
        }
    }

    /// <summary>Pasa a un modo en el que ya se entró: lo que se abra de acá en más es de ese modo.</summary>
    private void Usar(ModoTrabajo nuevo)
    {
        Modo = nuevo;
        if (!conexiones.TryGetValue(nuevo, out var api))
        {
            return;
        }

        (apiUsuarios, apiRoles, apiAuditoria, apiArticulos, apiVentas) = (api, api, api, api, api);
        apiSesion = apiSesion is null ? null : api;
        apiStock = apiStock is null ? null : api;
        apiClientes = apiClientes is null ? null : api;
        apiFondos = apiFondos is null ? null : api;
        apiCompras = apiCompras is null ? null : api;
        apiEmpresa = apiEmpresa is null ? null : api;
        cuentasClientes = cuentasClientes is null ? null : api.CuentasClientes;
        cuentasProveedores = cuentasProveedores is null ? null : api.CuentasProveedores;
        foreach (var inicio in Pestanas.OfType<InicioViewModel>())
        {
            inicio.UsarApi(api);
        }
    }

    /// <summary>Una pantalla que depende del modo se busca entre las de este modo: puede haber una igual del otro.</summary>
    private PestanaViewModel? Buscar(string titulo) => Pestanas.FirstOrDefault(p => p.Titulo == titulo && (p.ModoPropio is null || p.ModoPropio == Modo));

    private void Agregar(PestanaViewModel nueva)
    {
        nueva.ModoPropio = nueva is IDependeDelModo ? Modo : null;
        Pestanas.Add(nueva);
    }

    [RelayCommand]
    private void Abrir(string titulo)
    {
        if (apiVentas is not null && titulo is Titulos.Factura or Titulos.NotaCredito or Titulos.NotaDebito or Titulos.NotaPedido or Titulos.Remito)
        {
            var tipo = titulo switch
            {
                Titulos.NotaCredito => TipoComprobante.NotaCredito,
                Titulos.NotaDebito => TipoComprobante.NotaDebito,
                Titulos.NotaPedido => TipoComprobante.NotaPedido,
                Titulos.Remito => TipoComprobante.Remito,
                _ => TipoComprobante.Factura,
            };
            AbrirComprobante(tipo);
            return;
        }

        if (titulo == Titulos.PlanillaPedidos && Modo == ModoTrabajo.Negro)
        {
            PedirModo(ModoTrabajo.Blanco, titulo, AvisoPedidos);
            return;
        }

        var existente = Buscar(titulo);
        if (existente is null)
        {
            existente = Crear(titulo);
            Agregar(existente);
        }

        PestanaSeleccionada = existente;
    }

    /// <summary>Crea la pantalla correspondiente. Las que todavía no existen muestran un aviso.</summary>
    private PestanaViewModel Crear(string titulo)
    {
        switch (titulo)
        {
            case Titulos.Usuarios:
                var usuarios = new UsuariosViewModel(apiUsuarios);
                _ = usuarios.ActualizarAsync();
                return usuarios;
            case Titulos.Empresa when apiEmpresa is not null:
                var empresa = new EmpresaViewModel(apiEmpresa);
                _ = empresa.IniciarAsync();
                return empresa;
            case Titulos.Depositos when apiEmpresa is not null:
                var depositos = new DepositosViewModel(apiEmpresa);
                _ = depositos.IniciarAsync();
                return depositos;
            case Titulos.Etiquetas when apiEmpresa is not null:
                var etiquetas = new EtiquetasViewModel(apiArticulos, apiEmpresa);
                _ = etiquetas.IniciarAsync();
                return etiquetas;
            case Titulos.Backups when apiEmpresa is not null:
                var backups = new BackupsViewModel(apiEmpresa);
                _ = backups.IniciarAsync();
                return backups;
            case Titulos.Arca when apiEmpresa is not null:
                var arca = new ArcaViewModel(apiEmpresa);
                _ = arca.IniciarAsync();
                return arca;
            case Titulos.PuntosVenta when apiEmpresa is not null:
                var puntos = new PuntosVentaViewModel(apiEmpresa);
                _ = puntos.IniciarAsync();
                return puntos;
            case Titulos.Roles:
                var roles = new RolesViewModel(apiRoles);
                _ = roles.ActualizarAsync();
                return roles;
            case Titulos.Auditoria:
                var auditoria = new AuditoriaViewModel(apiAuditoria);
                _ = auditoria.IniciarAsync();
                return auditoria;
            case Titulos.Articulos:
                var articulos = new ArticulosViewModel(apiArticulos, Sesion.TienePermiso(Permisos.ArticulosEditar),
                    Sesion.TienePermiso(Permisos.ArticulosUbicacion), Sesion.TienePermiso(Permisos.ArticulosPrecios), VeCostos);
                _ = articulos.IniciarAsync();
                return articulos;
            case Titulos.ArticulosInactivos:
                var inactivos = new ArticulosInactivosViewModel(apiArticulos, Sesion.TienePermiso(Permisos.ArticulosEditar));
                _ = inactivos.ActualizarAsync();
                return inactivos;
            case Titulos.CargaMarcas:
                return new CargaMarcasViewModel(apiArticulos);
            case Titulos.Clasificaciones:
                var clasificaciones = new ClasificacionesViewModel(apiArticulos);
                _ = clasificaciones.IniciarAsync();
                return clasificaciones;
            case Titulos.Cotizacion:
                var cotizacion = new CotizacionViewModel(apiArticulos);
                _ = cotizacion.IniciarAsync();
                return cotizacion;
            case Titulos.ListasPrecios:
                var listas = new ListasPreciosViewModel(apiArticulos, Sesion.TienePermiso(Permisos.ArticulosPrecios), VeCostos);
                listas.ListadoPedido += async lista => await ImprimirListadoAsync(empresa => ArmadorImpresos.ListaPrecios(empresa, lista));
                _ = listas.IniciarAsync();
                return listas;
            case Titulos.ActualizacionCostos:
                var actualizacion = new ActualizacionCostosViewModel(apiArticulos);
                _ = actualizacion.IniciarAsync();
                return actualizacion;
            case Titulos.ConsultaStock when apiStock is not null:
                var consultaStock = new ConsultaStockViewModel(apiStock, apiArticulos, VeCostos);
                consultaStock.ListadoPedido += async (filas, bajoMinimo, filtro) =>
                    await ImprimirListadoAsync(empresa => ArmadorImpresos.ListadoStock(empresa, filas, bajoMinimo, filtro));
                _ = consultaStock.IniciarAsync();
                return consultaStock;
            case Titulos.AjustesStock when apiStock is not null:
                var ajusteStock = new AjusteStockViewModel(apiStock, apiArticulos);
                _ = ajusteStock.IniciarAsync();
                return ajusteStock;
            case Titulos.Clientes when apiClientes is not null:
                var clientes = new ClientesViewModel(apiClientes, Sesion.TienePermiso(Permisos.ClientesEditar), apiVentas, apiArticulos);
                clientes.ListadoPedido += async (filas, filtro) => await ImprimirListadoAsync(empresa => ArmadorImpresos.ListadoClientes(empresa, filas, filtro));
                _ = clientes.IniciarAsync();
                return clientes;
            case Titulos.Proveedores when apiCompras is not null:
                var proveedores = new ProveedoresViewModel(apiCompras, Sesion.TienePermiso(Permisos.ProveedoresEditar));
                _ = proveedores.IniciarAsync();
                return proveedores;
            case Titulos.GenerarOrden or Titulos.OrdenCompra when apiCompras is not null && Modo != ModoTrabajo.Blanco:
                return new AvisoModoViewModel(titulo, "Las órdenes de compra se hacen en modo blanco. Cambiá de modo con Ctrl+2.");
            case Titulos.GenerarOrden when apiCompras is not null:
                var generar = new GenerarOrdenViewModel(apiCompras, apiArticulos, CotizacionAsync);
                generar.OrdenPedida += (cuenta, pedidos) =>
                {
                    if (Pestanas.OfType<CompraViewModel>().Any(c => c is { EsOrden: true, CantidadArticulos: > 0 }))
                    {
                        generar.Error = "En la pestaña \"Orden de compra\" hay una sin confirmar. Confirmala, o tocá Nuevo para descartarla, y volvé a generar.";
                        return;
                    }

                    Abrir(Titulos.OrdenCompra);
                    if (PestanaSeleccionada is CompraViewModel destino)
                    {
                        _ = destino.CargarGeneradaAsync(cuenta, pedidos);
                    }
                };
                _ = generar.IniciarAsync();
                return generar;
            case Titulos.OrdenCompra or Titulos.FacturaProveedor or Titulos.NotaCreditoProveedor or Titulos.NotaDebitoProveedor when apiCompras is not null && Modo != ModoTrabajo.Gris:
                var compra = new CompraViewModel(apiCompras, titulo switch
                {
                    Titulos.OrdenCompra => TipoCompra.OrdenCompra,
                    Titulos.NotaCreditoProveedor => TipoCompra.NotaCredito,
                    Titulos.NotaDebitoProveedor => TipoCompra.NotaDebito,
                    _ => TipoCompra.Factura,
                }, Modo, Sesion.NombreCompleto, CotizacionAsync);
                compra.PagoPedido += c =>
                {
                    if (!Sesion.TienePermiso(Permisos.ComprasPagos))
                    {
                        compra.Mensaje += " Queda para que la pague quien maneja los pagos.";
                        return;
                    }

                    Abrir(Titulos.CuentaProveedores);
                    if (PestanaSeleccionada is CuentaCorrienteViewModel pago)
                    {
                        _ = pago.PagarComprobanteAsync(new CuentaElegida(c.ProveedorId, c.ProveedorCodigo, c.RazonSocial, c.Cuit), c.Id);
                    }
                };
                compra.OrdenGrabada += c =>
                {
                    foreach (var origen in Pestanas.OfType<GenerarOrdenViewModel>())
                    {
                        origen.AlGrabar(c);
                    }
                };
                _ = compra.IniciarAsync();
                return compra;
            case Titulos.OrdenCompra or Titulos.FacturaProveedor or Titulos.NotaCreditoProveedor or Titulos.NotaDebitoProveedor when apiCompras is not null:
                return new AvisoModoViewModel(titulo, "En modo gris no se cargan compras. Cambiá de modo con Ctrl+2.");
            case Titulos.ComprobantesRecibidos or Titulos.OrdenesCompra when apiCompras is not null:
                var recibidas = new ComprasRecibidasViewModel(apiCompras, titulo == Titulos.OrdenesCompra, Modo != ModoTrabajo.Gris, apiArticulos);
                recibidas.SiguientePedido += c =>
                {
                    Abrir(recibidas.EsOrdenes ? Titulos.FacturaProveedor : Titulos.NotaCreditoProveedor);
                    if (PestanaSeleccionada is CompraViewModel destino)
                    {
                        _ = destino.TraerAsync(c.Id);
                    }
                };
                recibidas.EtiquetasPedidas += c =>
                {
                    Abrir(Titulos.Etiquetas);
                    if (PestanaSeleccionada is EtiquetasViewModel destino)
                    {
                        _ = destino.TraerAsync(c);
                    }
                };
                recibidas.PuedeCargarFactura = Sesion.TienePermiso(Permisos.ComprasComprobantes);
                recibidas.PuedeEtiquetar = Sesion.TienePermiso(Permisos.ArticulosEtiquetas) && apiEmpresa is not null;
                _ = recibidas.IniciarAsync();
                return recibidas;
            case Titulos.PlanillaPedidos when apiVentas is not null:
                var planilla = new PlanillaPedidosViewModel(apiVentas);
                _ = planilla.IniciarAsync();
                return planilla;
            case Titulos.ConsultaVentas when apiVentas is not null:
                var consultaVentas = new ConsultaVentasViewModel(apiVentas, Modo);
                _ = consultaVentas.IniciarAsync();
                return consultaVentas;
            case Titulos.LibroIvaVentas or Titulos.LibroIvaCompras when Modo == ModoTrabajo.Negro:
                return new AvisoModoViewModel(titulo, "El libro IVA es de las facturas: los presupuestos no entran. Pasá a blanco o a gris con Ctrl+2.");
            case Titulos.LibroIvaVentas when apiVentas is not null:
                var ivaVentas = new LibroIvaViewModel(apiVentas, apiClientes, apiStock);
                _ = ivaVentas.IniciarAsync();
                return ivaVentas;
            case Titulos.LibroIvaCompras when apiCompras is not null:
                var ivaCompras = new LibroIvaViewModel(apiCompras);
                _ = ivaCompras.IniciarAsync();
                return ivaCompras;
            case Titulos.ComprobantesEmitidos or Titulos.RemitosSinFacturar when apiVentas is not null:
                var emitidos = new ComprobantesViewModel(apiVentas, titulo == Titulos.RemitosSinFacturar);
                emitidos.NotaCreditoPedida += factura =>
                {
                    AbrirComprobante(TipoComprobante.NotaCredito);
                    if (PestanaSeleccionada is FacturacionViewModel nota)
                    {
                        _ = nota.TraerOriginalAsync(factura);
                    }
                };
                _ = emitidos.IniciarAsync();
                return emitidos;
            case Titulos.CuentaCorriente or Titulos.CuentaProveedores when Cuentas(titulo) is { } cuentas:
                var cuenta = new CuentaCorrienteViewModel(cuentas, CotizacionAsync, PuedeCobrar(cuentas));
                cuenta.MovimientosPedidos += c => AbrirPara<MovimientosCuentaViewModel>(cuentas.Textos.Movimientos, m => m.Buscador, c);
                OfrecerCuentas(cuenta.Medios, cuentas.Textos.DeProveedores);
                return cuenta;
            case Titulos.MovimientosCuenta or Titulos.MovimientosProveedor when Cuentas(titulo) is { } cuentas:
                return new MovimientosCuentaViewModel(cuentas);
            case Titulos.DeudasClientes or Titulos.DeudasProveedores when Cuentas(titulo) is { } cuentas:
                var deudas = new DeudasViewModel(cuentas);
                deudas.CuentaPedida += c => AbrirPara<CuentaCorrienteViewModel>(cuentas.Textos.Cuenta, m => m.Buscador, c);
                _ = deudas.BuscarAsync();
                return deudas;
            case Titulos.PlanillaCobros or Titulos.PlanillaPagos when Cuentas(titulo) is { } cuentas:
                var cobros = new PlanillaCobrosViewModel(cuentas, PuedeCobrar(cuentas));
                _ = cobros.BuscarAsync();
                return cobros;
            case Titulos.CarteraCheques or Titulos.ChequesRechazados when apiFondos is not null && cuentasClientes is not null:
                var cartera = new CarteraChequesViewModel(apiFondos, cuentasClientes, titulo == Titulos.ChequesRechazados);
                cartera.SeguimientoPedido += c =>
                {
                    Abrir(Titulos.SeguimientoCheques);
                    _ = (PestanaSeleccionada as SeguimientoChequesViewModel)?.VerAsync(c);
                };
                _ = cartera.IniciarAsync();
                return cartera;
            case Titulos.SeguimientoCheques when apiFondos is not null:
                var seguimiento = new SeguimientoChequesViewModel(apiFondos);
                seguimiento.ImpresionDeCheque += async cheque =>
                {
                    if (apiEmpresa is not null)
                    {
                        AbrirImpresion(ArmadorImpresos.SeguimientoCheque((await apiEmpresa.EmpresaAsync()).Valor ?? new EmpresaDto(""), cheque));
                    }
                };
                return seguimiento;
            case Titulos.ChequesPropios when apiFondos is not null:
                var propios = new ChequesPropiosViewModel(apiFondos);
                _ = propios.IniciarAsync();
                return propios;
            case Titulos.CuentasBancarias when apiFondos is not null:
                var bancarias = new CuentasBancariasViewModel(apiFondos);
                _ = bancarias.IniciarAsync();
                return bancarias;
            case Titulos.MovimientosBancarios or Titulos.CajaDiaria when apiFondos is not null:
                var movimientos = new MovimientosFondosViewModel(apiFondos, titulo == Titulos.CajaDiaria, Modo != ModoTrabajo.Gris);
                _ = movimientos.IniciarAsync();
                return movimientos;
            case Titulos.Tablas when apiVentas is not null && apiFondos is not null:
                var tablas = new TablasViewModel(apiVentas, apiFondos);
                _ = tablas.IniciarAsync();
                return tablas;
            case Titulos.ClavesModo when apiVentas is not null:
                var claves = new ClavesModoViewModel(apiVentas);
                _ = claves.IniciarAsync();
                return claves;
            case Titulos.MiClave when apiSesion is not null:
                var miClave = new MiClaveViewModel(apiSesion, Sesion);
                _ = miClave.IniciarAsync();
                return miClave;
            default:
                return new PestanaViewModel(titulo, "Pantalla en construcción.");
        }
    }

    /// <summary>Vista preliminar abierta sobre la pantalla. null: ninguna.</summary>
    [ObservableProperty]
    private ImpresionViewModel? impresion;

    private void AbrirImpresion(ClaseImpreso clase, Guid id)
    {
        if (apiEmpresa is not null)
        {
            Abrir(new ImpresionViewModel(apiEmpresa, impresora, clase, id));
        }
    }

    /// <summary>Un listado armado en la PC, con los datos de la empresa arriba.</summary>
    private async Task ImprimirListadoAsync(Func<EmpresaDto, IDocumentoImprimible> armar)
    {
        if (apiEmpresa is not null)
        {
            AbrirImpresion(armar((await apiEmpresa.EmpresaAsync()).Valor ?? new EmpresaDto("")));
        }
    }

    private void AbrirImpresion(IDocumentoImprimible documento)
    {
        if (apiEmpresa is not null)
        {
            Abrir(new ImpresionViewModel(apiEmpresa, impresora, documento));
        }
    }

    private void Abrir(ImpresionViewModel nueva)
    {
        nueva.Cerrada += () => Impresion = null;
        Impresion = nueva;
        _ = nueva.IniciarAsync();
    }

    /// <summary>De quién son las cuentas de esa pantalla: de clientes o de proveedores.</summary>
    private ICuentas? Cuentas(string titulo) =>
        titulo is Titulos.CuentaProveedores or Titulos.MovimientosProveedor or Titulos.DeudasProveedores or Titulos.PlanillaPagos ? cuentasProveedores : cuentasClientes;

    /// <summary>Registrar un cobro, o un pago si son cuentas de proveedores.</summary>
    private bool PuedeCobrar(ICuentas cuentas) => Modo != ModoTrabajo.Gris
        && (cuentas.Textos.DeProveedores ? Sesion.TienePermiso(Permisos.ComprasPagos)
            : Sesion.TienePermiso(Permisos.FacturasCrear) || Sesion.TienePermiso(Permisos.PresupuestosCrear));

    private void OfrecerCuentas(MediosPagoViewModel medios, bool aProveedor = false)
    {
        if (apiFondos is not null)
        {
            _ = medios.CargarOpcionesAsync(apiFondos, aProveedor ? apiCompras : null);
        }
    }

    private async Task<decimal?> CotizacionAsync() => (await apiArticulos.CotizacionVigenteAsync()).Valor?.Valor;

    /// <summary>Abre una pantalla de cuenta corriente con ese cliente ya elegido.</summary>
    private void AbrirPara<T>(string titulo, Func<T, BuscadorCuentaViewModel> buscador, CuentaElegida cuenta)
        where T : PestanaViewModel
    {
        Abrir(titulo);
        if (PestanaSeleccionada is T pantalla)
        {
            _ = buscador(pantalla).ElegirAsync(cuenta);
        }
    }

    /// <summary>Atajo Ctrl+F10, para todos los que pueden consultar ventas.</summary>
    [RelayCommand(CanExecute = nameof(PuedeConsultarVentas))]
    private void AbrirConsultaVentas() => Abrir(Titulos.ConsultaVentas);

    [RelayCommand(CanExecute = nameof(PuedeCambiarClave))]
    private void AbrirMiClave() => Abrir(Titulos.MiClave);

    // ---------- Comprobantes y modos ----------

    /// <summary>Blanco: facturas. Negro: presupuestos (fondo oscuro). Gris: solo consulta.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoModo), nameof(EsModoNegro), nameof(EsModoGris), nameof(EsModoBlanco))]
    private ModoTrabajo modo;

    public string TextoModo => Modo switch
    {
        ModoTrabajo.Negro => "Modo negro · presupuestos",
        ModoTrabajo.Gris => "Modo gris · consulta",
        _ => "Modo blanco · facturas",
    };

    public bool EsModoBlanco => Modo == ModoTrabajo.Blanco;

    public bool EsModoNegro => Modo == ModoTrabajo.Negro;

    public bool EsModoGris => Modo == ModoTrabajo.Gris;

    public bool PuedeCambiarModo => apiVentas is not null;

    public static IReadOnlyList<OpcionModo> Modos { get; } =
    [
        new(ModoTrabajo.Blanco, "Blanco (facturas)"),
        new(ModoTrabajo.Negro, "Negro (presupuestos)"),
        new(ModoTrabajo.Gris, "Gris (solo consulta)"),
    ];

    [ObservableProperty]
    private bool mostrarCambioModo;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PideClave))]
    private OpcionModo? modoElegido;

    /// <summary>Volver a blanco no pide clave.</summary>
    public bool PideClave => ModoElegido is { Modo: not ModoTrabajo.Blanco };

    [ObservableProperty]
    private string claveModo = "";

    [ObservableProperty]
    private string? errorModo;

    /// <summary>Por qué se pide cambiar de modo, si no lo pidió la persona.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoCambiarModo))]
    private string? avisoModo;

    public string TextoCambiarModo => AvisoModo is null ? "Cambiar" : "Cambiar a modo blanco";

    private const string AvisoPedidos = "Las notas de pedido se hacen en modo blanco.";

    /// <summary>Se dispara al abrir el cambio de modo, para que la vista lleve el foco a la clave.</summary>
    public event Action? CambioModoAbierto;

    /// <summary>F4: factura en blanco, presupuesto en negro.</summary>
    [RelayCommand(CanExecute = nameof(PuedeCambiarModo))]
    private void AbrirFacturacion() => AbrirComprobante(TipoComprobante.Factura);

    /// <summary>Ctrl+2: elegir el modo y escribir su clave.</summary>
    [RelayCommand(CanExecute = nameof(PuedeCambiarModo))]
    private void PedirCambioModo() => PedirModo(Modo == ModoTrabajo.Blanco ? ModoTrabajo.Negro : ModoTrabajo.Blanco, null);

    [RelayCommand]
    private void CancelarCambioModo()
    {
        MostrarCambioModo = false;
        abrirAlCambiarModo = null;
    }

    [RelayCommand]
    private async Task CambiarModoAsync()
    {
        if (apiVentas is null || ModoElegido is null)
        {
            return;
        }

        ErrorModo = null;
        if (ModoElegido.Modo == Modo)
        {
            MostrarCambioModo = false;
            AbrirPendiente();
            return;
        }

        var r = await apiVentas.EntrarEnModoAsync(ModoElegido.Modo.ToString(), PideClave ? ClaveModo : null);
        if (!r.Correcto)
        {
            ErrorModo = r.Error;
            ClaveModo = "";
            return;
        }

        var nuevo = ModoElegido.Modo;
        conexiones[nuevo] = r.Valor!;
        ClaveModo = "";
        MostrarCambioModo = false;
        Usar(nuevo);

        // Lo del modo anterior queda abierto, pero se pasa a algo del nuevo: lo último que se abrió, o Inicio.
        if (PestanaSeleccionada?.ModoPropio is { } deOtro && deOtro != nuevo)
        {
            PestanaSeleccionada = Pestanas.LastOrDefault(p => p.ModoPropio == nuevo) ?? Pestanas[0];
        }
        else if (PestanaSeleccionada is InicioViewModel inicio)
        {
            _ = inicio.ActualizarAsync(); // cada modo ve lo suyo
        }

        AbrirPendiente();
    }

    private void AbrirPendiente()
    {
        if (abrirAlCambiarModo is { } titulo)
        {
            abrirAlCambiarModo = null;
            Abrir(titulo);
        }
    }

    private void PedirModo(ModoTrabajo sugerido, string? despues, string? aviso = null)
    {
        abrirAlCambiarModo = despues;
        AvisoModo = aviso;
        ModoElegido = Modos.First(m => m.Modo == sugerido);
        ClaveModo = "";
        ErrorModo = null;
        MostrarCambioModo = true;
        CambioModoAbierto?.Invoke();
    }

    private void AbrirComprobante(TipoComprobante tipo)
    {
        if (apiVentas is null)
        {
            return;
        }

        if (tipo == TipoComprobante.NotaPedido && Modo != ModoTrabajo.Blanco)
        {
            PedirModo(ModoTrabajo.Blanco, Titulos.NotaPedido, AvisoPedidos);
            return;
        }

        var titulo = FacturacionViewModel.TituloPara(Modo, tipo);
        var existente = Buscar(titulo);
        if (existente is null)
        {
            var permiso = tipo switch
            {
                TipoComprobante.NotaPedido => Permisos.PedidosCrear,
                TipoComprobante.Remito => Permisos.RemitosCrear,
                _ when Modo == ModoTrabajo.Negro => Permisos.PresupuestosCrear,
                _ => Permisos.FacturasCrear,
            };
            existente = Modo == ModoTrabajo.Gris
                ? new AvisoModoViewModel(titulo, "En modo gris no se hacen comprobantes. Cambiá de modo con Ctrl+2.")
                : !Sesion.TienePermiso(permiso)
                    ? new AvisoModoViewModel(titulo, "Tu usuario no tiene permiso para hacer este comprobante.")
                    : new FacturacionViewModel(apiVentas, Sesion, Modo, tipo, apiArticulos);
            Agregar(existente);
            if (existente is FacturacionViewModel comprobante)
            {
                _ = comprobante.IniciarAsync(); // vendedores, cotización y opciones de los combos
                OfrecerCuentas(comprobante.Medios);
            }
        }

        PestanaSeleccionada = existente;
    }

    [RelayCommand]
    private void CerrarSesion() => SesionCerrada?.Invoke();

    [RelayCommand]
    private void Cerrar(PestanaViewModel pestana)
    {
        if (pestana.Titulo == Titulos.Inicio)
        {
            return;
        }

        Pestanas.Remove(pestana);
        PestanaSeleccionada ??= Pestanas.LastOrDefault();
    }
}

/// <summary>Una opción del cambio de modo (Ctrl+2).</summary>
public sealed record OpcionModo(ModoTrabajo Modo, string Nombre);
