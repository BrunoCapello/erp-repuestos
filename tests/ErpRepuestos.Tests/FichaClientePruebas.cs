using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;
using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Contratos.Clientes;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Domain.Ventas;

namespace ErpRepuestos.Tests;

/// <summary>Las solapas de la ficha del cliente y lo que cambian en la venta. Datos inventados.</summary>
public sealed class FichaClientePruebas(BaseDeDatosDePrueba bd) : PruebasConApi(bd)
{
    private static DateOnly Hoy => DateOnly.FromDateTime(DateTime.Today);

    private static GuardarClienteDto Datos(string razon) => new(null, razon, null, "20123456786", "ResponsableInscripto",
        null, null, null, null, null, null, "Publico", 0, 0, true, null, null);

    private static NuevoComprobanteDto Venta(string tipo, Guid cliente, Guid articulo, bool enCuenta = true, bool valida = true) =>
        new(tipo, cliente, [new NuevoItemDto(articulo, 1)], enCuenta || tipo != "Factura" ? [] : [Efectivo(2420)],
            CondicionVenta: enCuenta && tipo == "Factura" ? "CuentaCorriente" : "Contado", ValidaCuentaCorriente: valida);

    private async Task<FacturacionViewModel> PantallaAsync(TipoComprobante tipo, string codigoCliente)
    {
        var vm = new FacturacionViewModel(new ClienteApi(Admin),
            new Sesion("admin", "Administrador", false, [RolesPredefinidos.Administrador], Permisos.Todos), ModoTrabajo.Blanco, tipo);
        await vm.IniciarAsync();
        vm.CodigoCliente = codigoCliente;
        await vm.BuscarClientePorCodigoAsync();
        return vm;
    }

    [Fact]
    public async Task La_cuenta_se_frena_a_mano_o_por_dias_vencidos_y_queda_solo_contado()
    {
        var a = await ArticuloAsync("Cadena de la ficha");
        await StockAsync(a.Id, 50);
        var datos = Datos("Motos Frenadas") with { DiasVencidosMaximo = 10 };
        var c = await EnviarAsync<ClienteDto>("/clientes", datos);
        Assert.Null(c.CuentaBloqueada);

        // Vencida hace 10 días todavía puede; hace 11, no.
        await ConfirmarAsync(Venta("Factura", c.Id, a.Id) with { Fecha = Hoy.AddDays(-40), FechaVencimiento = Hoy.AddDays(-10) });
        Assert.Null((await LeerAsync<ClienteDto>($"/clientes/{c.Id}")).CuentaBloqueada);
        await ConfirmarAsync(Venta("Factura", c.Id, a.Id) with { Fecha = Hoy.AddDays(-41), FechaVencimiento = Hoy.AddDays(-11) });
        Assert.Contains("vencida hace 11 días", (await LeerAsync<ClienteDto>($"/clientes/{c.Id}")).CuentaBloqueada);
        await RechazaAsync("/comprobantes", Venta("Factura", c.Id, a.Id), "solo de contado");
        await RechazaAsync("/comprobantes", Venta("Factura", c.Id, a.Id) with { CondicionVenta = "Contado", Pagos = [new("CuentaCorriente", 2420)] }, "solo de contado");
        await RechazaAsync("/comprobantes", Venta("NotaPedido", c.Id, a.Id), "Valida cuenta corriente");
        await ConfirmarAsync(Venta("NotaPedido", c.Id, a.Id, valida: false));
        await ConfirmarAsync(Venta("Factura", c.Id, a.Id, enCuenta: false));

        // Sin control de días vuelve a andar; deshabilitada a mano, no.
        await EnviarAsync<ClienteDto>($"/clientes/{c.Id}", datos with { DiasVencidosMaximo = null }, put: true);
        await ConfirmarAsync(Venta("Factura", c.Id, a.Id));
        await EnviarAsync<ClienteDto>($"/clientes/{c.Id}", datos with { DiasVencidosMaximo = null, CuentaDeshabilitada = true }, put: true);
        await RechazaAsync("/comprobantes", Venta("Factura", c.Id, a.Id), "deshabilitada");

        var vm = await PantallaAsync(TipoComprobante.Factura, c.Codigo);
        Assert.False(vm.PuedeCuentaCorriente);
        Assert.Equal(CondicionVenta.Contado, vm.CondicionElegida!.Valor);
        Assert.Contains("deshabilitada", vm.AvisoCuenta);
    }

    [Fact]
    public async Task No_facturable_condicion_habitual_y_datos_fijos()
    {
        var a = await ArticuloAsync("Espejo de la ficha");
        await StockAsync(a.Id, 5);
        var datos = Datos("Motos Parámetros") with { Facturable = false };
        var c = await EnviarAsync<ClienteDto>("/clientes", datos);
        Assert.Equal("admin", c.UsuarioAlta);
        Assert.Equal(Hoy, c.FechaAlta);
        foreach (var tipo in new[] { "Factura", "NotaPedido", "Remito" })
        {
            await RechazaAsync("/comprobantes", Venta(tipo, c.Id, a.Id), "no facturable");
        }

        var bloqueada = await PantallaAsync(TipoComprobante.Factura, c.Codigo);
        Assert.Null(bloqueada.Cliente);
        Assert.Contains("no facturable", bloqueada.Error);

        await RechazaAsync($"/clientes/{c.Id}", datos with { CondicionHabitual = "Otra" }, "condición habitual", put: true);
        await RechazaAsync($"/clientes/{c.Id}", datos with { PrioridadPedido = 12 }, "prioridad", put: true);
        await EnviarAsync<ClienteDto>($"/clientes/{c.Id}", datos with { Facturable = true, CondicionHabitual = "Contado", ListaFija = true, PrioridadPedido = 3 }, put: true);
        var vm = await PantallaAsync(TipoComprobante.Factura, c.Codigo);
        Assert.Equal(CondicionVenta.Contado, vm.CondicionElegida!.Valor);
        Assert.True(vm.PuedeCuentaCorriente);
        Assert.False(vm.PuedeCambiarLista);
        Assert.True(vm.PuedeCambiarVendedor);
        Assert.Equal(3, (await PantallaAsync(TipoComprobante.NotaPedido, c.Codigo)).Prioridad);
    }

    [Fact]
    public async Task El_descuento_mas_especifico_se_propone_en_el_renglon()
    {
        var rubro = await EnviarAsync<ClasificacionDto>("/rubros", new GuardarClasificacionDto("Rubro con descuento"));
        var marca = await EnviarAsync<ClasificacionDto>("/marcas", new GuardarClasificacionDto("Marca con descuento"));
        async Task<ArticuloDto> Nuevo(string nombre, Guid? r, Guid? m) => await EnviarAsync<ArticuloDto>("/articulos",
            new GuardarArticuloDto(null, nombre, r, null, m, "Pesos", 1000, 100, null, "General", null, null, null, 0, null));
        var deRubro = await Nuevo("Solo rubro", rubro.Id, null);
        var deMarca = await Nuevo("Rubro y marca", rubro.Id, marca.Id);
        var propio = await Nuevo("Con descuento propio", rubro.Id, marca.Id);
        var ninguno = await Nuevo("Sin nada", null, null);

        var datos = Datos("Motos Descuento") with
        {
            Descuentos = [new("Rubro", rubro.Id, 5), new("Marca", marca.Id, 8), new("Articulo", propio.Id, 12.5m)],
        };
        await RechazaAsync("/clientes", datos with { Descuentos = [new("Marca", rubro.Id, 5)] }, "no existe");
        await RechazaAsync("/clientes", datos with { Descuentos = [new("Rubro", rubro.Id, 5), new("Rubro", rubro.Id, 6)] }, "repetido");
        await RechazaAsync("/clientes", datos with { Descuentos = [new("Rubro", rubro.Id, 0)] }, "100 %");
        var c = await EnviarAsync<ClienteDto>("/clientes", datos);
        Assert.Contains(c.Descuentos!, d => d is { Tipo: "Articulo", Porcentaje: 12.5m, Descripcion: "Con descuento propio" } && d.Codigo == propio.Codigo);

        var vm = await PantallaAsync(TipoComprobante.Factura, c.Codigo);
        foreach (var (articulo, esperado) in new[] { (deRubro, 5m), (deMarca, 8m), (propio, 12.5m), (ninguno, (decimal?)null) })
        {
            var fila = vm.Renglones.Last();
            fila.Codigo = articulo.Codigo;
            await vm.BuscarArticuloAsync(fila);
            Assert.Equal(esperado, fila.Bonificacion);
        }

        // Guardar sin mandar los descuentos no los borra; mandar la lista vacía, sí.
        Assert.Equal(3, (await EnviarAsync<ClienteDto>($"/clientes/{c.Id}", datos with { Descuentos = null }, put: true)).Descuentos!.Count);
        var uno = await EnviarAsync<ClienteDto>($"/clientes/{c.Id}", datos with { Descuentos = [new("Rubro", rubro.Id, 7)] }, put: true);
        Assert.Equal(7, Assert.Single(uno.Descuentos!).Porcentaje);
        Assert.Empty((await EnviarAsync<ClienteDto>($"/clientes/{c.Id}", datos with { Descuentos = [] }, put: true)).Descuentos!);
    }

    [Fact]
    public async Task La_ficha_abre_en_ventana_y_guarda_todas_las_solapas()
    {
        var rubro = await EnviarAsync<ClasificacionDto>("/rubros", new GuardarClasificacionDto("Rubro de la ventana"));
        var a = await ArticuloAsync("Bujía de la ventana");
        var c = await EnviarAsync<ClienteDto>("/clientes", Datos("Ventana Motos") with { NombreFantasia = "La Ventanita", Documento = "30.555.666", Email = "taller@ejemplo.test" });
        await EnviarAsync<ClienteDto>("/clientes", Datos("Otra Moto") with { Cuit = "27111111117" });

        // Un campo para cada búsqueda.
        foreach (var filtro in new[] { "razonSocial=motos ventana", "nombreFantasia=ventanita", "documento=30555", "email=taller@", "cuit=20-1234&razonSocial=ventana" })
        {
            Assert.Equal([c.Id], (await LeerAsync<PaginaDto<ClienteResumenDto>>($"/clientes?{filtro}")).Items.Select(x => x.Id));
        }

        Assert.Empty((await LeerAsync<PaginaDto<ClienteResumenDto>>("/clientes?razonSocial=ventanita")).Items);

        var api = new ClienteApi(Admin);
        var vm = new ClientesViewModel(api, puedeEditar: true, api, api);
        await vm.IniciarAsync();
        vm.FiltroRazonSocial.Texto = "ventana";
        await vm.BuscarCommand.ExecuteAsync(null);
        for (var i = 0; i < 100 && vm.Ficha?.Id != c.Id; i++)
        {
            await Task.Delay(20, Ct);
        }

        await vm.AbrirAsync();
        Assert.True(vm is { VentanaAbierta: true, Editando: true });

        vm.Barrio = "Centro";
        vm.FechaNacimiento = new DateTime(1980, 5, 4);
        vm.DiasVencidosMaximo = 60;
        vm.WebStock = true;
        var rubros = vm.DescuentosRubros;
        rubros.Opcion = rubros.Opciones.First(o => o.Id == rubro.Id);
        rubros.Porcentaje = 5;
        await vm.GuardarCommand.ExecuteAsync(null);
        Assert.Contains("sin agregar", vm.Error);
        rubros.Agregar();
        var articulos = vm.DescuentosArticulos;
        articulos.Porcentaje = 10;
        articulos.Agregar();
        Assert.NotNull(articulos.Error);
        articulos.Buscador!.Texto = "bujía ventana";
        await articulos.Buscador.BuscarAsync();
        Assert.StartsWith(a.Codigo, articulos.Buscador.Texto);
        articulos.Agregar();
        rubros.Seleccionada = rubros.Filas[0];
        rubros.Modificar();
        rubros.Porcentaje = 6;
        rubros.Agregar();
        await vm.GuardarCommand.ExecuteAsync(null);
        Assert.Null(vm.Error);
        Assert.False(vm.VentanaAbierta);

        var guardado = await LeerAsync<ClienteDto>($"/clientes/{c.Id}");
        Assert.Equal(("Centro", new DateOnly(1980, 5, 4), 60), (guardado.Barrio, guardado.FechaNacimiento, guardado.DiasVencidosMaximo));
        Assert.Equal(new PermisosWebDto(Stock: true), guardado.PermisosWeb);
        Assert.Equal([("Articulo", 10m), ("Rubro", 6m)], guardado.Descuentos!.Select(d => (d.Tipo, d.Porcentaje)));

        IReadOnlyList<ClienteResumenDto> impresos = [];
        var filtros = "";
        vm.ListadoPedido += (filas, texto) => (impresos, filtros) = (filas, texto);
        await vm.ImprimirAsync();
        Assert.Equal(c.Id, Assert.Single(impresos).Id);
        Assert.Equal("razón social ventana", filtros);

        var soloVer = new ClientesViewModel(api, puedeEditar: false, api, api);
        await soloVer.IniciarAsync();
        await soloVer.AbrirAsync();
        Assert.True(soloVer is { VentanaAbierta: true, Editando: false });
        soloVer.CancelarCommand.Execute(null);
        Assert.False(soloVer.VentanaAbierta);
    }
}
