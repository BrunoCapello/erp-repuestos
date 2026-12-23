using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;
using ErpRepuestos.Contratos.Articulos;
using ErpRepuestos.Contratos.Compras;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Contratos.Ventas;

namespace ErpRepuestos.Tests;

/// <summary>Los proveedores de cada artículo: ficha, filtros, último ingreso y grilla de venta. Datos inventados.</summary>
public sealed class ProveedoresArticuloPruebas(BaseDeDatosDePrueba bd) : PruebasConApi(bd)
{
    private Task<ProveedorDto> ProveedorAsync(string razon) => EnviarAsync<ProveedorDto>("/proveedores", new GuardarProveedorDto(null, razon, null, null, "ConsumidorFinal"));

    private Task<ArticuloDto> LeerArticuloAsync(Guid id) => LeerAsync<ArticuloDto>($"/articulos/{id}");

    private Task<CompraDto> ComprarAsync(ProveedorDto p, ArticuloDto a, int numero, DateOnly recepcion, bool mueveStock = true) =>
        EnviarAsync<CompraDto>("/compras/comprobantes", new NuevaCompraDto("Factura", p.Id, [new NuevoItemCompraDto(a.Id, null, 5, 100)], "A", 7, numero)
            with { Fecha = recepcion, FechaRecepcion = recepcion, MueveStock = mueveStock });

    [Fact]
    public async Task La_compra_agrega_el_proveedor_y_la_fecha_de_ingreso_vuelve_atras_si_se_anula()
    {
        var uno = await ProveedorAsync("Ingreso Uno");
        var dos = await ProveedorAsync("Ingreso Dos");
        var a = await ArticuloAsync("Espejo con ingreso");
        Assert.Empty((await LeerArticuloAsync(a.Id)).Proveedores!);

        var hoy = DateOnly.FromDateTime(DateTime.Today);
        await ComprarAsync(uno, a, 1, hoy.AddDays(-20));
        var ultima = await ComprarAsync(dos, a, 2, hoy.AddDays(-3));
        await ComprarAsync(uno, a, 3, hoy, mueveStock: false); // no entró mercadería

        var ficha = await LeerArticuloAsync(a.Id);
        Assert.Equal([("Ingreso Dos", hoy.AddDays(-3)), ("Ingreso Uno", hoy.AddDays(-20))], ficha.Proveedores!.Select(p => (p.RazonSocial, p.UltimoIngreso!.Value)));

        // En la venta se ve el del último ingreso.
        var cliente = await ClienteAsync("Cliente ve proveedor");
        var venta = await LeerAsync<ArticuloVentaDto>($"/ventas/articulos/codigo/{a.Codigo}?clienteId={cliente.Id}");
        Assert.Equal("Ingreso Dos", venta.Proveedor);

        await EnviarAsync<CompraDto>($"/compras/comprobantes/{ultima.Id}/anular", new AnularDto("Mal cargada"));
        ficha = await LeerArticuloAsync(a.Id);
        Assert.Equal([("Ingreso Uno", (DateOnly?)hoy.AddDays(-20)), ("Ingreso Dos", null)], ficha.Proveedores!.Select(p => (p.RazonSocial, p.UltimoIngreso)));
    }

    [Fact]
    public async Task Los_proveedores_de_la_ficha_se_cargan_se_filtran_y_se_quitan()
    {
        var api = new ClienteApi(Admin);
        var uno = await ProveedorAsync("Frenos Demo SA");
        var dos = await ProveedorAsync("Plásticos Demo SRL");
        var a = await ArticuloAsync("Guardabarro con proveedor");
        await ArticuloAsync("Guardabarro sin proveedor");

        var vm = new ArticulosViewModel(api, puedeDatos: true, puedeUbicacion: true, puedePrecios: true, veCostos: true);
        await vm.IniciarAsync();
        vm.FiltroTexto.Texto = "guardabarro con";
        await vm.ActualizarCommand.ExecuteAsync(null);
        await EsperarAsync(() => vm.Ficha?.Id == a.Id);
        vm.PosicionArancelaria = " 8714.10.00 ";
        vm.AgregarProveedorCommand.Execute(null);
        vm.Proveedores[0].Proveedor.Texto = uno.Codigo; // alcanza con el código
        vm.Proveedores[0].CodigoArticulo = "FD-100/A";
        vm.AgregarProveedorCommand.Execute(null);
        vm.Proveedores[1].CodigoArticulo = "X";
        await vm.GuardarCommand.ExecuteAsync(null);
        Assert.Contains("falta elegir", vm.Error);
        vm.Proveedores[1].Proveedor.Texto = "plásticos";
        await vm.GuardarCommand.ExecuteAsync(null);
        Assert.Null(vm.Error);
        Assert.Equal(("8714.10.00", 2), (vm.Ficha!.PosicionArancelaria, vm.Ficha.Proveedores!.Count));

        // La barra también busca por el código que le da el proveedor (entero o una parte), y se combina con los filtros.
        vm.FiltroProveedor.Texto = "Frenos Demo";
        vm.FiltroTexto.Texto = "d-100";
        await vm.ActualizarCommand.ExecuteAsync(null);
        Assert.Equal((a.Id, "Frenos Demo SA", "FD-100/A"), Assert.Single(vm.Articulos.Select(x => (x.Id, x.Proveedor, x.CodigoProveedor))));
        vm.FiltroProveedor.Texto = dos.Codigo;
        await vm.ActualizarCommand.ExecuteAsync(null);
        Assert.Empty(vm.Articulos); // ese código es del otro proveedor
        vm.FiltroProveedor.Texto = "no existe";
        await vm.ActualizarCommand.ExecuteAsync(null);
        Assert.StartsWith("Elegí el proveedor", vm.Error);

        // Guardar sin mandar proveedores (otra pantalla) no los borra; mandar la lista, sí.
        var datos = new GuardarArticuloDto(null, a.Descripcion, null, null, null, "Pesos", 1000, 100, null, "General", null, null, null, 0, null);
        Assert.Equal(2, (await EnviarAsync<ArticuloDto>($"/articulos/{a.Id}", datos, put: true)).Proveedores!.Count);
        await RechazaAsync($"/articulos/{a.Id}", datos with { Proveedores = [new(uno.Id, null), new(uno.Id, "1")] }, "repetido", put: true);
        var quedo = await EnviarAsync<ArticuloDto>($"/articulos/{a.Id}", datos with { Proveedores = [new(dos.Id, "P9")] }, put: true);
        Assert.Equal((dos.Id, "P9"), Assert.Single(quedo.Proveedores!.Select(p => (p.ProveedorId, p.CodigoArticulo))));
    }

    private static async Task EsperarAsync(Func<bool> listo)
    {
        for (var i = 0; i < 100 && !listo(); i++)
        {
            await Task.Delay(50);
        }

        Assert.True(listo());
    }
}
