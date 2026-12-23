using System.Net;
using System.Net.Http.Json;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;
using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Contratos.Clientes;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Contratos.Tesoreria;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Domain.Ventas;

namespace ErpRepuestos.Tests;

/// <summary>La pantalla de facturación (F4) y el cambio de modo (Ctrl+2) contra la API real, con datos inventados.</summary>
public sealed class PantallaFacturacionPruebas(BaseDeDatosDePrueba bd) : IClassFixture<BaseDeDatosDePrueba>, IAsyncLifetime
{
    private static readonly Sesion Admin = new("admin", "Administrador", false, [RolesPredefinidos.Administrador], Permisos.Todos);

    private ApiDePrueba api = null!;
    private HttpClient http = null!;
    private ClienteApi cliente = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        api = new ApiDePrueba(bd.CadenaConexion);
        http = await api.ComoAdminAsync();
        cliente = new ClienteApi(http, () => api.Fabrica.CreateClient());
    }

    public async ValueTask DisposeAsync() => await api.DisposeAsync();

    [Fact]
    public async Task Factura_de_mostrador_en_la_grilla_y_cobro_en_efectivo()
    {
        var consumidor = await ClienteAsync("Consumidor final de prueba");
        var articulo = await ArticuloAsync("BUJIA PANTALLA PRUEBA", 1000, 100); // público: $ 2.000 + IVA = $ 2.420

        var vm = new FacturacionViewModel(cliente, Admin, ModoTrabajo.Blanco, TipoComprobante.Factura);
        await vm.IniciarAsync();
        var focos = new List<string>();
        vm.FocoPedido += (campo, _) => focos.Add(campo);

        vm.Buscador.Texto = consumidor.Codigo;
        await vm.Buscador.BuscarAsync();
        Assert.Equal("B", vm.Letra);
        Assert.False(vm.PuedeCuentaCorriente); // consumidor final: el combo Comprobante queda bloqueado en contado
        Assert.Equal("Factura contado", vm.CondicionElegida!.Texto);

        var fila = Assert.Single(vm.Renglones);
        fila.Codigo = articulo.Codigo;
        await vm.BuscarArticuloAsync(fila);
        Assert.Equal(2420m, fila.PrecioUnitario);
        Assert.Equal(2, vm.Renglones.Count); // siempre queda un renglón vacío al final
        fila.Cantidad = 2;
        fila.Bonificacion = 10;
        vm.ConfirmarFila(fila);

        Assert.Equal(4356m, vm.Total);
        Assert.Equal(["Codigo", "Cantidad", "Codigo"], focos); // cliente → artículo → cantidad → renglón siguiente

        // Enter con el código vacío en el último renglón pasa a confirmar; Enter en un monto vacío carga lo que falta.
        await vm.BuscarArticuloAsync(vm.Renglones.Last());
        Assert.True(vm.MostrarCobro);
        vm.Medios.Completar(vm.Medios.Primero(MedioPago.Efectivo));
        Assert.Equal(0m, vm.Medios.Diferencia);
        await vm.CerrarComprobanteAsync();

        Assert.Null(vm.Error);
        Assert.Equal("Factura", vm.UltimoComprobante!.Nombre);
        Assert.Equal(4356m, vm.UltimoComprobante.Total);
        Assert.Equal("Contado", vm.UltimoComprobante.CondicionVenta);
        Assert.False(Assert.Single(vm.Renglones).Cargado);
        Assert.Contains("grabado", vm.Mensaje);
    }

    [Fact]
    public async Task En_el_cobro_se_ofrece_el_saldo_a_favor_y_nunca_usa_mas_de_lo_que_hay()
    {
        var taller = await ClienteAsync("Taller de pantalla con saldo", "Monotributo");
        var articulo = await ArticuloAsync("CADENA PANTALLA SALDO", 1000, 100);
        (await http.PostAsJsonAsync("/recibos", new NuevoReciboDto(taller.Id, [], [new("Efectivo", 420)]), Ct)).EnsureSuccessStatusCode();
        var vm = new FacturacionViewModel(cliente, Admin, ModoTrabajo.Blanco, TipoComprobante.Factura);
        vm.Buscador.Texto = taller.Codigo;
        await vm.Buscador.BuscarAsync();
        Assert.Equal(("Saldo a favor", 420m.ToString("C2")), (vm.RotuloSaldo, vm.TextoSaldo));

        vm.Renglones[0].Codigo = articulo.Codigo;
        await vm.BuscarArticuloAsync(vm.Renglones[0]);
        await vm.ConfirmarAsync();
        var saldo = vm.Medios.Primero(MedioPago.SaldoAFavor);
        vm.Medios.Completar(saldo);
        Assert.Equal((420m, 2000m), (saldo.Monto, vm.Medios.Diferencia));
        var retencion = vm.Medios.Primero(MedioPago.Retencion);
        Assert.Equal("Ingresos Brutos", retencion.Detalle);
        (retencion.Monto, retencion.Numero) = (50, "123");
        vm.Medios.Completar(vm.Medios.Primero(MedioPago.Efectivo));
        await vm.CerrarComprobanteAsync();
        Assert.Null(vm.Error);
        Assert.Equal(0m, (await cliente.SaldoCuentaCorrienteAsync(taller.Id)).Valor!.AFavor);
    }

    [Fact]
    public async Task El_vendedor_es_quien_ingreso_salvo_que_el_cliente_tenga_vendedor_fijo()
    {
        (await http.PostAsJsonAsync("/usuarios", new CrearUsuarioDto("vendpantalla", "Vendedor Pantalla", "Vendedor", "1234", null, EsVendedor: true), Ct)).EnsureSuccessStatusCode();
        async Task<ClienteDto> Con(string nombre, bool fijo) => (await (await http.PostAsJsonAsync("/clientes", new GuardarClienteDto(null, nombre, null, null, "ConsumidorFinal",
            null, null, null, null, null, null, "Publico", 0, 0, false, null, null, Vendedor: "vendpantalla", VendedorFijo: fijo), Ct)).Content.ReadFromJsonAsync<ClienteDto>(Ct))!;
        var suelto = await Con("Cliente con vendedor habitual", false);
        var fijo = await Con("Cliente con vendedor fijo", true);

        // No está marcado como vendedor, pero es quien ingresó.
        var vm = new FacturacionViewModel(cliente, Admin with { Usuario = "mostrador", NombreCompleto = "Persona de Mostrador" }, ModoTrabajo.Blanco, TipoComprobante.Factura);
        await vm.IniciarAsync();
        Assert.Equal("Persona de Mostrador", vm.VendedorElegido!.Nombre);

        async Task Elegir(ClienteDto c)
        {
            vm.Buscador.Texto = c.Codigo;
            await vm.Buscador.BuscarAsync();
        }

        await Elegir(suelto);
        Assert.Equal("mostrador", vm.VendedorElegido!.Usuario);
        vm.VendedorElegido = vm.Vendedores.Single(v => v.Usuario == "vendpantalla"); // se puede cambiar
        vm.Nuevo();
        Assert.Equal("mostrador", vm.VendedorElegido!.Usuario);

        await Elegir(fijo);
        Assert.Equal(("vendpantalla", false), (vm.VendedorElegido!.Usuario, vm.PuedeCambiarVendedor));
        await Elegir(suelto);
        Assert.Equal(("mostrador", true), (vm.VendedorElegido!.Usuario, vm.PuedeCambiarVendedor));
    }

    [Fact]
    public void En_el_cobro_un_Enter_carga_y_el_segundo_cierra_desde_cualquier_monto()
    {
        var medios = new MediosPagoViewModel();
        var cierres = 0;
        medios.Completo += () => cierres++;
        medios.Reiniciar(10872.58m, 1450);
        var efectivo = medios.Primero(MedioPago.Efectivo);
        var tarjeta = medios.Primero(MedioPago.Tarjeta);

        Assert.True(medios.Enter(efectivo));
        Assert.Equal((10872.58m, 0m, 0), (efectivo.Monto, medios.Diferencia, cierres));
        Assert.True(medios.Enter(efectivo));
        Assert.Equal(1, cierres);
        Assert.True(medios.Enter(tarjeta)); // vacío, con todo ya asignado
        Assert.Equal((2, 0m), (cierres, medios.Diferencia));

        efectivo.Monto = 100;
        Assert.False(medios.Enter(efectivo)); // parcial: sigue en el medio que viene
        Assert.True(medios.Enter(tarjeta));
        Assert.Equal((10772.58m, 2), (tarjeta.Monto, cierres));
    }

    [Fact]
    public void Copiar_renglones_deja_uno_por_linea_y_la_linea_completa_con_tabulaciones()
    {
        DatosFila[] filas = [new("2832", "CAMARA DE PRUEBA ", "Proveedor Uno", 2, 10, 6267.8m, 11282.04m), new("3054", "BUJIA DE PRUEBA", null, 1.5m, null, 100, 150)];
        var salto = Environment.NewLine;
        Assert.Equal($"2832{salto}3054", CopiaFilas.Texto(filas, CampoFila.Codigo));
        Assert.Equal($"CAMARA DE PRUEBA{salto}BUJIA DE PRUEBA", CopiaFilas.Texto(filas, CampoFila.Descripcion));
        Assert.Equal("Proveedor Uno", CopiaFilas.Texto(filas[..1], CampoFila.Proveedor));
        Assert.Equal($"2{salto}1,5", CopiaFilas.Texto(filas, CampoFila.Cantidad));
        Assert.Equal($"6267,80{salto}100,00", CopiaFilas.Texto(filas, CampoFila.Precio));
        Assert.Equal($"2832\tCAMARA DE PRUEBA\tProveedor Uno\t2\t10\t6267,80\t11282,04{salto}3054\tBUJIA DE PRUEBA\t1,5\t\t100,00\t150,00", CopiaFilas.Texto(filas, CampoFila.Todo));
    }

    [Fact]
    public async Task Factura_cuenta_corriente_se_graba_sin_cobro()
    {
        var taller = await ClienteAsync("Taller de pantalla con cuenta", "Monotributo", cuentaCorriente: true);
        var articulo = await ArticuloAsync("CADENA PANTALLA PRUEBA", 1000, 100);
        var vm = new FacturacionViewModel(cliente, Admin, ModoTrabajo.Blanco, TipoComprobante.Factura);

        vm.Buscador.Texto = taller.Codigo;
        await vm.Buscador.BuscarAsync();
        Assert.True(vm.PuedeCuentaCorriente);
        vm.CondicionElegida = vm.Condiciones.Single(c => c.Valor == CondicionVenta.CuentaCorriente);
        Assert.Equal("Factura cuenta corriente", vm.CondicionElegida.Texto);

        var fila = vm.Renglones[0];
        fila.Codigo = articulo.Codigo;
        await vm.BuscarArticuloAsync(fila);
        await vm.ConfirmarAsync();

        Assert.False(vm.MostrarCobro);
        Assert.Null(vm.Error);
        Assert.Equal("CuentaCorriente", vm.UltimoComprobante!.CondicionVenta);
        Assert.Equal(2420m, (await cliente.SaldoCuentaCorrienteAsync(taller.Id)).Valor!.Saldo);
    }

    [Fact]
    public async Task En_dolares_se_ve_en_USD_y_se_graba_en_pesos()
    {
        var consumidor = await ClienteAsync("Consumidor en dolares de prueba");
        var articulo = await ArticuloAsync("ESPEJO PANTALLA PRUEBA", 1000, 100); // $ 2.420 con IVA
        var vm = new FacturacionViewModel(cliente, Admin, ModoTrabajo.Blanco, TipoComprobante.Factura) { Cotizacion = 1210 };

        vm.Buscador.Texto = consumidor.Codigo;
        await vm.Buscador.BuscarAsync();
        Assert.False(vm.HayPedidos || vm.HayRemitos); // consumidor final: sin botones Pedidos ni Remitos
        var fila = vm.Renglones[0];
        fila.Codigo = articulo.Codigo;
        await vm.BuscarArticuloAsync(fila);
        vm.MonedaElegida = FacturacionViewModel.Monedas[1];

        Assert.Equal(2m, vm.Total);
        Assert.Equal(2420m, vm.TotalPesos);
        await vm.ConfirmarAsync();
        Assert.Equal(2420m, vm.TotalACobrar);
        vm.Medios.Completar(vm.Medios.Primero(MedioPago.Efectivo));
        await vm.CerrarComprobanteAsync();

        Assert.Null(vm.Error);
        Assert.Equal(("Dolares", 1210m, 2420m), (vm.UltimoComprobante!.Moneda, vm.UltimoComprobante.Cotizacion, vm.UltimoComprobante.Total));
    }

    [Fact]
    public async Task No_cierra_si_falta_asignar_parte_del_total()
    {
        var consumidor = await ClienteAsync("Consumidor parcial de prueba");
        var articulo = await ArticuloAsync("FILTRO PANTALLA PRUEBA", 500, 100);
        var vm = new FacturacionViewModel(cliente, Admin, ModoTrabajo.Blanco, TipoComprobante.Factura);

        vm.Buscador.Texto = consumidor.Codigo;
        await vm.Buscador.BuscarAsync();
        vm.Renglones[0].Codigo = articulo.Codigo;
        await vm.BuscarArticuloAsync(vm.Renglones[0]);
        await vm.ConfirmarAsync();
        vm.Medios.Primero(MedioPago.Efectivo).Monto = 100;
        await vm.CerrarComprobanteAsync();

        Assert.Contains("Falta asignar", vm.Error);
        Assert.Null(vm.UltimoComprobante);
    }

    [Fact]
    public async Task Ctrl2_pasa_a_negro_con_la_clave_y_F4_abre_presupuesto()
    {
        var guardado = await cliente.GuardarClavesModoAsync(new ClavesModoDto("negro-prueba", "gris-prueba"));
        Assert.True(guardado.Correcto, guardado.Error);

        var principal = new VentanaPrincipalViewModel(Admin, cliente, cliente, cliente, cliente, cliente, cliente, cliente, cliente);
        principal.AbrirFacturacionCommand.Execute(null);
        Assert.IsType<FacturacionViewModel>(principal.PestanaSeleccionada);
        Assert.Equal("Factura", principal.PestanaSeleccionada!.Titulo);

        principal.PedirCambioModoCommand.Execute(null);
        Assert.Equal(ModoTrabajo.Negro, principal.ModoElegido!.Modo);
        principal.ClaveModo = "equivocada";
        await principal.CambiarModoCommand.ExecuteAsync(null);
        Assert.NotNull(principal.ErrorModo);
        Assert.Equal(ModoTrabajo.Blanco, principal.Modo);

        principal.ClaveModo = "negro-prueba";
        await principal.CambiarModoCommand.ExecuteAsync(null);
        Assert.Equal(ModoTrabajo.Negro, principal.Modo);
        Assert.False(principal.MostrarCambioModo);
        // La factura a medio hacer queda abierta, en su modo.
        var factura = Assert.IsType<FacturacionViewModel>(Assert.Single(principal.Pestanas, p => p is FacturacionViewModel));
        Assert.Equal((ModoTrabajo.Blanco, "Factura"), (factura.ModoPropio, factura.TextoPestana));

        principal.AbrirFacturacionCommand.Execute(null);
        var presupuesto = Assert.IsType<FacturacionViewModel>(principal.PestanaSeleccionada);
        Assert.Equal("Presupuesto", presupuesto.Titulo);
        Assert.True(presupuesto.EsNegro);
        Assert.Equal("Presupuesto · negro", presupuesto.TextoPestana);

        // Cada una se graba en su modo, se haga en el orden que se haga.
        var consumidor = await ClienteAsync("Cliente de los dos modos");
        var articulo = await ArticuloAsync("ESPEJO DOS MODOS PRUEBA", 1000, 100);
        foreach (var (pantalla, letraYNombre) in new[] { (factura, "Factura"), (presupuesto, "Presupuesto") })
        {
            principal.PestanaSeleccionada = pantalla;
            Assert.Equal(pantalla.ModoPropio, principal.Modo);
            pantalla.Buscador.Texto = consumidor.Codigo;
            await pantalla.Buscador.BuscarAsync();
            pantalla.Renglones[0].Codigo = articulo.Codigo;
            await pantalla.BuscarArticuloAsync(pantalla.Renglones[0]);
            pantalla.Renglones[0].Cantidad = 1;
            await pantalla.ConfirmarAsync();
            pantalla.Medios.Completar(pantalla.Medios.Primero(MedioPago.Efectivo));
            await pantalla.CerrarComprobanteAsync();
            Assert.Null(pantalla.Error);
            Assert.Equal(letraYNombre, pantalla.UltimoComprobante!.Nombre);
        }

        // Volver a blanco no pide clave.
        principal.PedirCambioModoCommand.Execute(null);
        Assert.False(principal.PideClave);
        await principal.CambiarModoCommand.ExecuteAsync(null);
        Assert.Equal(ModoTrabajo.Blanco, principal.Modo);
    }

    [Fact]
    public async Task Nota_de_pedido_en_negro_avisa_y_pasa_a_blanco()
    {
        await cliente.GuardarClavesModoAsync(new ClavesModoDto("negro-menu", null));
        var principal = new VentanaPrincipalViewModel(Admin, cliente, cliente, cliente, cliente, cliente, cliente, cliente, cliente);

        Assert.DoesNotContain(principal.Modulos.SelectMany(m => m.Grupos).SelectMany(g => g.Opciones), o => o.Titulo == Titulos.Presupuesto);
        principal.PedirCambioModoCommand.Execute(null);
        principal.ClaveModo = "negro-menu";
        await principal.CambiarModoCommand.ExecuteAsync(null);
        Assert.Equal(ModoTrabajo.Negro, principal.Modo);

        foreach (var titulo in new[] { Titulos.NotaPedido, Titulos.PlanillaPedidos })
        {
            principal.AbrirCommand.Execute(titulo);
            Assert.True(principal.MostrarCambioModo);
            Assert.Equal("Las notas de pedido se hacen en modo blanco.", principal.AvisoModo);
            Assert.False(principal.PideClave);
            Assert.DoesNotContain(principal.Pestanas, p => p.Titulo == titulo);
        }

        await principal.CambiarModoCommand.ExecuteAsync(null);
        Assert.Equal(ModoTrabajo.Blanco, principal.Modo);
        Assert.Equal(Titulos.PlanillaPedidos, principal.PestanaSeleccionada!.Titulo);
    }

    [Fact]
    public async Task Nota_de_pedido_se_confirma_en_la_planilla_y_la_factura_trae_lo_confirmado()
    {
        var consumidor = await ClienteAsync("Cliente de pedido en pantalla", "Monotributo", cuentaCorriente: true);
        var articulo = await ArticuloAsync("MANUBRIO PANTALLA PRUEBA", 1000, 100); // $ 2.420 con IVA

        var np = new FacturacionViewModel(cliente, Admin, ModoTrabajo.Blanco, TipoComprobante.NotaPedido);
        np.Buscador.Texto = consumidor.Codigo;
        await np.Buscador.BuscarAsync();
        Assert.Equal("X", np.Letra);
        np.Renglones[0].Codigo = articulo.Codigo;
        await np.BuscarArticuloAsync(np.Renglones[0]);
        np.Renglones[0].Cantidad = 3;
        await np.ConfirmarAsync();
        Assert.False(np.MostrarCobro);
        Assert.Equal("Nota de pedido", np.UltimoComprobante!.Nombre);

        // Sin confirmar, la factura no muestra el botón Pedidos.
        var antes = new FacturacionViewModel(cliente, Admin, ModoTrabajo.Blanco, TipoComprobante.Factura);
        antes.Buscador.Texto = consumidor.Codigo;
        await antes.Buscador.BuscarAsync();
        Assert.False(antes.HayPedidos);

        // Planilla: pidió 3 y hay 3; se carga en Preparado.
        var planilla = new PlanillaPedidosViewModel(cliente) { Texto = consumidor.RazonSocial };
        await planilla.IniciarAsync();
        Assert.Equal("Sin empezar", Assert.Single(planilla.Notas).Estado);
        await planilla.AbrirAsync();
        var renglonNp = planilla.Renglones[0];
        Assert.Equal((3m, 3m, 0m), (renglonNp.Cantidad, renglonNp.Pendiente, renglonNp.Preparado));
        Assert.True(planilla.PrepararPendiente(renglonNp)); // el primer Enter pone lo pendiente
        Assert.Equal(3m, renglonNp.Preparado);
        Assert.False(planilla.PrepararPendiente(renglonNp)); // el segundo confirma
        renglonNp.Preparado = 4;
        planilla.ConfirmarPreparado(renglonNp);
        Assert.Contains("lo pendiente (3)", planilla.Error);
        renglonNp.Preparado = 3;
        planilla.ConfirmarPreparado(renglonNp);
        await planilla.GuardarAsync();
        Assert.Null(planilla.Error);
        await planilla.VolverAsync();
        Assert.Equal("Preparado", Assert.Single(planilla.Notas).Estado);

        var fa = new FacturacionViewModel(cliente, Admin, ModoTrabajo.Blanco, TipoComprobante.Factura);
        fa.Buscador.Texto = consumidor.Codigo;
        await fa.Buscador.BuscarAsync();
        Assert.True(fa.HayPedidos); // el botón Pedidos aparece solo porque hay una nota de pedido sin facturar
        Assert.False(fa.HayRemitos);
        await fa.TraerPendientesAsync("NotaPedido");
        Assert.True(fa.MostrarPendientes);
        fa.Pendientes.Alternar(fa.Pendientes.Lineas[0]);
        fa.Pendientes.Aceptar();

        var renglon = Assert.Single(fa.Renglones, r => r.Cargado);
        Assert.Equal((3m, 2420m), (renglon.Cantidad, renglon.PrecioUnitario));
        Assert.StartsWith("Nota de pedido NP ", renglon.Origen);

        // Se factura una parte: se corrige la cantidad y el renglón sigue atado a la nota de pedido.
        renglon.Cantidad = 2;
        fa.ConfirmarFila(renglon);
        await fa.ConfirmarAsync();
        fa.Medios.Completar(fa.Medios.Primero(MedioPago.Efectivo));
        await fa.CerrarComprobanteAsync();
        Assert.Null(fa.Error);
        Assert.Equal(4840m, fa.UltimoComprobante!.Total);

        var quedan = await cliente.PendientesAsync(consumidor.Id);
        Assert.Equal(1m, Assert.Single(Assert.Single(quedan.Valor!).Items).Pendiente);

        // En la planilla queda 1 pendiente, ya preparado; se puede volver atrás sin tocar lo entregado.
        await planilla.AbrirAsync();
        renglonNp = planilla.Renglones[0];
        Assert.Equal((2m, 1m, 1m), (renglonNp.Facturado, renglonNp.Pendiente, renglonNp.Preparado));
        renglonNp.Preparado = 0;
        await planilla.GuardarAsync();
        Assert.Null(planilla.Error);
        Assert.Empty((await cliente.PendientesAsync(consumidor.Id)).Valor!);
        planilla.ConfirmarTodo();
        Assert.Equal(1m, planilla.Renglones[0].Preparado);
    }

    private async Task<ClienteDto> ClienteAsync(string razonSocial, string condicionIva = "ConsumidorFinal", bool cuentaCorriente = false)
    {
        var datos = new GuardarClienteDto(null, razonSocial, null, condicionIva == "ConsumidorFinal" ? null : "20123456786", condicionIva,
            null, null, null, null, null, null, "Publico", 0, 0, cuentaCorriente, null, null);
        var respuesta = await http.PostAsJsonAsync("/clientes", datos, Ct);
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        return (await respuesta.Content.ReadFromJsonAsync<ClienteDto>(Ct))!;
    }

    private async Task<ArticuloDto> ArticuloAsync(string descripcion, decimal costo, decimal publico)
    {
        var datos = new GuardarArticuloDto(null, descripcion, null, null, null, "Pesos", costo, publico, null, "General", null, null, null, 0, null);
        var respuesta = await http.PostAsJsonAsync("/articulos", datos, Ct);
        Assert.Equal(HttpStatusCode.Created, respuesta.StatusCode);
        return (await respuesta.Content.ReadFromJsonAsync<ArticuloDto>(Ct))!;
    }
}
