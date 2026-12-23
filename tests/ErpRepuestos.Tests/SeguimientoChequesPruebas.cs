using ErpRepuestos.Client.Impresion;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;
using ErpRepuestos.Contratos.Compras;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Contratos.Tesoreria;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Tesoreria;

namespace ErpRepuestos.Tests;

/// <summary>Bancos y sucursales con su número, y la historia de un cheque de terceros. Todo inventado.</summary>
public sealed class SeguimientoChequesPruebas(BaseDeDatosDePrueba bd) : PruebasConApi(bd)
{
    private static readonly DateOnly Hoy = DateOnly.FromDateTime(DateTime.Today);

    private ClienteApi Cliente => new(Admin);

    private Task<List<SeguimientoChequeDto>> SeguirAsync(string numero) => LeerAsync<List<SeguimientoChequeDto>>("/cheques/seguimiento?numero=" + Uri.EscapeDataString(numero));

    private async Task<ItemTablaDto> BancoAsync(string codigo) => (await LeerAsync<List<ItemTablaDto>>("/tablas/Banco")).Single(b => b.Codigo == codigo);

    [Theory]
    [InlineData("011-043-00001234", "011", "043", "00001234")]
    [InlineData("01104300001234", "011", "043", "00001234")]
    [InlineData("1234", null, null, "1234")]
    [InlineData("ABC-1", null, null, "ABC1")]
    [InlineData(null, null, null, "")]
    public void Lee_el_numero_completo(string? texto, string? banco, string? sucursal, string numero) =>
        Assert.Equal(new NumeroCheque(banco, sucursal, numero), NumeroCheque.Leer(texto));

    [Fact]
    public async Task Los_bancos_tienen_su_numero_y_las_sucursales_se_administran_por_banco()
    {
        var nacion = await BancoAsync("011");
        Assert.Equal("Nación", nacion.Nombre);
        await RechazaAsync("/tablas/Banco", new GuardarItemTablaDto("1234", "Banco largo"), "3 cifras");
        Assert.Null((await EnviarAsync<ItemTablaDto>("/tablas/Banco", new GuardarItemTablaDto(null, "Billetera inventada"))).Codigo);

        var ruta = $"/bancos/{nacion.Id}/sucursales";
        var centro = await EnviarAsync<SucursalBancoDto>(ruta, new GuardarSucursalBancoDto("43", "Centro"));
        Assert.Equal("043", centro.Codigo);
        await RechazaAsync(ruta, new GuardarSucursalBancoDto("043", "Otra"), "Centro");
        await RechazaAsync(ruta, new GuardarSucursalBancoDto("x", "Otra"), "3 cifras");
        await EnviarAsync<SucursalBancoDto>($"{ruta}/{centro.Id}", new GuardarSucursalBancoDto("043", "Centro", Activa: false), put: true);
        Assert.Empty(await LeerAsync<List<SucursalBancoDto>>(ruta));

        // Alta rápida: el banco que ya está no se repite; el que falta se crea con su sucursal, o no se crea nada.
        await RechazaAsync("/bancos/agregar", new AgregarBancoDto("900", "Banco del Ensayo", "", "Sin número"), "sucursal");
        Assert.DoesNotContain(await LeerAsync<List<ItemTablaDto>>("/tablas/Banco"), b => b.Nombre == "Banco del Ensayo");
        var nuevo = await EnviarAsync<BancoAgregadoDto>("/bancos/agregar", new AgregarBancoDto("900", "Banco del Ensayo", "7", "Norte"));
        Assert.Equal(("900", "007"), (nuevo.Banco.Codigo, nuevo.Sucursal!.Codigo));
        var otra = await EnviarAsync<BancoAgregadoDto>("/bancos/agregar", new AgregarBancoDto("900", "Con otro nombre", "8", "Sur"));
        Assert.Equal((nuevo.Banco.Id, "Banco del Ensayo"), (otra.Banco.Id, otra.Banco.Nombre));
    }

    [Fact]
    public async Task La_historia_muestra_con_que_entro_que_pago_y_a_donde_fue()
    {
        await EnviarAsync<BancoAgregadoDto>("/bancos/agregar", new AgregarBancoDto("007", null, "101", "Puerto"));
        var cliente = await ClienteAsync("Taller seguido", "Monotributo", cuentaCorriente: true);
        var articulo = await ArticuloAsync("Farol del cheque", costo: 1000);
        await StockAsync(articulo.Id, 5);
        var factura = await ConfirmarAsync(new NuevoComprobanteDto("Factura", cliente.Id, [new NuevoItemDto(articulo.Id, 1)], [new("CuentaCorriente", 2420)]));
        var recibo = await EnviarAsync<ReciboDto>("/recibos", new NuevoReciboDto(cliente.Id, [new AplicacionDto("Comprobante", factura.Id, 2420)],
            [new("Cheque", 2500, "Galicia", "00098765", Fecha: Hoy, Cheque: new DatosChequeDto("Puerto"))]));

        // Se guardó solo con los nombres: los números salieron de las tablas.
        var h = Assert.Single(await SeguirAsync("98765"));
        Assert.Equal("007-101-00098765", h.Cheque.NumeroCompleto);
        Assert.Equal(h.Cheque.Id, Assert.Single(await SeguirAsync("00710100098765")).Cheque.Id);
        Assert.Empty(await SeguirAsync("011-101-00098765"));
        Assert.Empty(await SeguirAsync("9876"));
        Assert.Empty(await SeguirAsync(""));
        Assert.Equal((recibo.NumeroCompleto, null, null), (h.Cheque.Origen, h.Destinatario, h.ComprobanteSalida));
        Assert.Equal([(factura.NumeroCompleto, 2420m, 2420m), (recibo.NumeroCompleto, 80m, 80m)], h.Imputados.Select(i => (i.Numero, i.Total, i.Pagado)));

        // Otro con el mismo número, de otro banco: entró al cobrar una factura.
        var contado = await ConfirmarAsync(new NuevoComprobanteDto("Factura", cliente.Id, [new NuevoItemDto(articulo.Id, 1)],
            [new("Efectivo", 420), new("Cheque", 2000, "Banco sin cargar", "888-001-00098765", Fecha: Hoy)]));
        var dos = await SeguirAsync("98765");
        Assert.Equal(2, dos.Count);
        var delMostrador = dos.Single(c => c.Cheque.Origen == contado.NumeroCompleto);
        Assert.Equal(("888-001-00098765", "Banco sin cargar"), (delMostrador.Cheque.NumeroCompleto, delMostrador.Cheque.Banco));
        Assert.Equal(2420m, Assert.Single(delMostrador.Imputados).Pagado);

        // Se entrega a un proveedor y vuelve rechazado: se sigue viendo a quién se le había dado.
        var proveedor = await EnviarAsync<ProveedorDto>("/proveedores", new GuardarProveedorDto(null, "Proveedor del cheque", null, null, "ConsumidorFinal"));
        var pago = await EnviarAsync<ReciboDto>("/compras/pagos", new NuevoReciboDto(proveedor.Id, [], [new("Cheque", 0, ChequeId: h.Cheque.Id)]));
        await EnviarAsync<ChequeDto>($"/cheques/{h.Cheque.Id}/rechazar", new RechazarChequeDto("Sin fondos"));
        h = await LeerAsync<SeguimientoChequeDto>($"/cheques/{h.Cheque.Id}/seguimiento");
        Assert.Equal((pago.NumeroCompleto, $"{proveedor.Codigo} - Proveedor del cheque", Hoy), (h.ComprobanteSalida, h.Destinatario, h.FechaSalida));

        // La pantalla y el papel.
        var vm = new SeguimientoChequesViewModel(Cliente) { Numero = "98765" };
        await vm.BuscarAsync();
        Assert.True(vm.VariosEncontrados);
        vm.Elegido = vm.Encontrados.Single(c => c.Cheque.Id == h.Cheque.Id);
        Assert.Equal(("Pago de cliente", "Pago a proveedor", "SI"), (vm.Elegido.TipoIngreso, vm.Elegido.Aplicacion, vm.Elegido.TextoRechazado));
        var papel = ArmadorImpresos.SeguimientoCheque(new EmpresaDto("Empresa inventada"), vm.Elegido);
        Assert.Contains(papel.Tablas[2].Filas, f => f[1] == pago.NumeroCompleto);
        Assert.NotEmpty(papel.Pdf());
        vm.Numero = "5555";
        await vm.BuscarAsync();
        Assert.Null(vm.Elegido);
        Assert.Contains("5555", vm.Error);
    }

    [Fact]
    public async Task Al_cargar_un_cheque_se_completa_por_numero_y_se_agrega_lo_que_falta()
    {
        await EnviarAsync<BancoAgregadoDto>("/bancos/agregar", new AgregarBancoDto("285", null, "020", "Terminal"));
        var catalogo = new CatalogoBancos();
        await catalogo.CargarAsync(Cliente);
        var vm = new BancoChequeViewModel(catalogo);

        Assert.Equal("285 - Macro", vm.Sugerir(false, "mac"));
        Assert.Equal("007 - Galicia", vm.Sugerir(false, "7"));
        vm.Banco = "285 - Macro";
        await EsperarAsync(() => vm.Sucursales.Count == 1);
        Assert.Equal("020 - Terminal", vm.Sugerir(true, "20"));

        // El número completo reparte los tres datos.
        vm = new BancoChequeViewModel(catalogo) { Numero = "285-020-00000077" };
        await EsperarAsync(() => vm.Sucursal == "020 - Terminal");
        Assert.Equal(("Macro", "285", "Terminal", "020", "00000077"), (vm.NombreBanco, vm.CodigoBanco, vm.NombreSucursal, vm.CodigoSucursal, vm.Numero));
        Assert.Null(vm.TextoFalta);

        // Al cambiar de banco, la sucursal anterior no queda.
        vm.Banco = "007 - Galicia";
        await EsperarAsync(() => vm.Sucursal == "");

        // Uno que no está: se avisa y se agrega ahí mismo.
        vm = new BancoChequeViewModel(catalogo) { Numero = "91000500000078" };
        await EsperarAsync(() => vm.TextoFalta is not null);
        Assert.Contains("910", vm.TextoFalta);
        vm.PedirAgregar();
        Assert.Equal(("910", "005", false), (vm.NuevoCodigoBanco, vm.NuevoCodigoSucursal, vm.BancoFijo));
        await vm.AgregarAsync();
        Assert.NotNull(vm.ErrorAgregar); // faltan los nombres
        (vm.NuevoBanco, vm.NuevaSucursal) = ("Banco Agregado", "Oeste");
        await vm.AgregarAsync();
        Assert.Null(vm.ErrorAgregar);
        Assert.Equal(("910 - Banco Agregado", "005 - Oeste", false), (vm.Banco, vm.Sucursal, vm.Agregando));
        Assert.Null(vm.TextoFalta);

        // Falta solo la sucursal: el banco no se toca.
        vm.Sucursal = "006";
        Assert.Contains("006", vm.TextoFalta);
        vm.PedirAgregar();
        Assert.True(vm.BancoFijo);
    }

    [Fact]
    public async Task Las_solapas_de_bancos_y_sucursales()
    {
        var tablas = new TablasViewModel(Cliente, Cliente);
        await tablas.IniciarAsync();
        var bancos = tablas.Tablas.OfType<TablaAuxiliar>().Single(t => t.Titulo == "Bancos");
        var sucursales = tablas.Tablas.OfType<SucursalesBancoViewModel>().Single();

        bancos.NuevoCommand.Execute(null);
        (bancos.Codigo, bancos.Nombre) = ("920", "Banco de la solapa");
        await bancos.GuardarCommand.ExecuteAsync(null);
        Assert.Null(bancos.Error);
        await EsperarAsync(() => !sucursales.Ocupado && sucursales.Bancos.Any(b => b.Codigo == "920"));

        // Mientras trae las del banco no se puede tocar "Nueva": la respuesta borraría lo escrito.
        var seOcupo = false;
        sucursales.PropertyChanged += (_, e) => seOcupo |= e.PropertyName == nameof(sucursales.Ocupado);
        sucursales.Banco = sucursales.Bancos.Single(b => b.Codigo == "920");
        Assert.True(seOcupo);
        await EsperarAsync(() => !sucursales.Ocupado); // "Nuevo" se habilita al terminar de traer las del banco
        Assert.Empty(sucursales.Items);
        sucursales.NuevoCommand.Execute(null);
        (sucursales.Codigo, sucursales.Nombre) = ("1", "Casa central");
        await sucursales.GuardarCommand.ExecuteAsync(null);
        Assert.Null(sucursales.Error);
        Assert.Equal(("001", "Casa central"), (sucursales.Seleccionado!.Codigo, sucursales.Seleccionado.Nombre));
    }

    private static async Task EsperarAsync(Func<bool> condicion)
    {
        for (var i = 0; i < 300 && !condicion(); i++)
        {
            await Task.Delay(10, Ct);
        }

        Assert.True(condicion());
    }
}
