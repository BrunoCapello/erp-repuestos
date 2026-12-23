using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;
using ErpRepuestos.Contratos.Clientes;
using ErpRepuestos.Contratos.Compras;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Seguridad;
using ErpRepuestos.Domain.Ventas;

namespace ErpRepuestos.Tests;

/// <summary>La barra única de clientes y proveedores: código, nombre o CUIT completo.</summary>
public sealed class BusquedaTitularesPruebas(BaseDeDatosDePrueba bd) : PruebasConApi(bd)
{
    private static readonly Sesion Sesion = new("admin", "Administrador", false, [RolesPredefinidos.Administrador], Permisos.Todos);

    private static GuardarClienteDto Cliente(string razon, string codigo, string? cuit = null, string? fantasia = null) =>
        new(codigo, razon, fantasia, cuit, "ConsumidorFinal", null, null, null, null, null, null, "Publico", 0, 0, true, null, null);

    private Task<ClienteDto> CrearAsync(GuardarClienteDto datos) => EnviarAsync<ClienteDto>("/clientes", datos);

    private async Task<List<string>> ClientesAsync(string texto) =>
        (await LeerAsync<PaginaDto<ClienteResumenDto>>($"/clientes?texto={Uri.EscapeDataString(texto)}")).Items.Select(c => c.RazonSocial).ToList();

    [Fact]
    public async Task El_codigo_no_se_mezcla_con_el_cuit_ni_con_el_nombre()
    {
        await CrearAsync(Cliente("Barra Uno", "2012"));
        await CrearAsync(Cliente("Barra Dos", "8801", "20-12345678-6")); // el CUIT empieza con el código de Uno
        await CrearAsync(Cliente("Motos 2012 Barra", "8802"));
        await CrearAsync(Cliente("Barra Cero", "08803"));

        Assert.Equal(["Barra Uno"], await ClientesAsync("2012"));
        Assert.Equal(["Barra Cero"], await ClientesAsync("8803")); // sin el cero de adelante
        Assert.Equal(["Barra Dos"], await ClientesAsync("20-12345678-6"));
        Assert.Equal(["Barra Dos"], await ClientesAsync("20123456786"));
        Assert.Empty(await ClientesAsync("20123456")); // una parte del CUIT no busca
        Assert.Equal(["Motos 2012 Barra"], await ClientesAsync("barra 2012"));
    }

    [Fact]
    public async Task Los_comprobantes_y_las_consultas_buscan_igual_que_la_barra()
    {
        var a = await ArticuloAsync("Artículo de la barra única");
        await StockAsync(a.Id, 10);
        var uno = await CrearAsync(Cliente("Taller Celeste", "7701", "27-11111111-7", "El Rayo"));
        var otro = await CrearAsync(Cliente("Taller Rosado", "77011"));
        foreach (var c in new[] { uno, otro })
        {
            await ConfirmarAsync(new NuevoComprobanteDto("Factura", c.Id, [new NuevoItemDto(a.Id, 1)], [Efectivo(2420)]));
        }

        foreach (var texto in new[] { "7701", "celeste", "rayo", "27111111117" })
        {
            Assert.Equal(["7701"], (await LeerAsync<ConsultaVentasDto>($"/ventas/consulta?texto={texto}")).Comprobantes.Select(c => c.ClienteCodigo));
            Assert.Equal(["Taller Celeste"], (await LeerAsync<LibroIvaDto>($"/ventas/libro-iva?texto={texto}")).Renglones.Select(r => r.RazonSocial));
        }
    }

    [Fact]
    public async Task La_factura_elige_el_cliente_desde_la_barra()
    {
        var uno = await CrearAsync(Cliente("Garaje Verde Norte", "6601"));
        await CrearAsync(Cliente("Garaje Verde Sur", "6602"));
        await CrearAsync(Cliente("Garaje Cerrado", "6603") with { Facturable = false });
        var vm = new FacturacionViewModel(new ClienteApi(Admin), Sesion, ModoTrabajo.Blanco, TipoComprobante.Factura);

        vm.Buscador.Texto = "verde";
        await vm.Buscador.BuscarAsync();
        Assert.True(vm.Buscador.MostrarCoincidencias);
        Assert.Equal(2, vm.Buscador.Coincidencias.Count);
        await vm.Buscador.ElegirAsync(); // Enter en la primera
        Assert.Equal((uno.Id, "6601 · Garaje Verde Norte"), (vm.Cliente!.Id, vm.Buscador.Texto));

        // Uno que no se puede facturar: avisa y queda el que estaba.
        vm.Buscador.Texto = "6603";
        await vm.Buscador.BuscarAsync();
        Assert.Contains("no facturable", vm.Error);
        Assert.Equal((uno.Id, "6601 · Garaje Verde Norte"), (vm.Cliente.Id, vm.Buscador.Texto));

        // Se escribe otra cosa y se va sin Enter: la barra vuelve a decir de quién es la factura.
        vm.Buscador.Texto = "otro";
        vm.Buscador.AlSalir();
        Assert.Equal("6601 · Garaje Verde Norte", vm.Buscador.Texto);
    }

    [Fact]
    public async Task El_proveedor_se_busca_igual()
    {
        var p = await EnviarAsync<ProveedorDto>("/proveedores", new GuardarProveedorDto("5501", "Importadora Violeta", "Violetas", "30-71234567-1", "ResponsableInscripto"));
        await EnviarAsync<ProveedorDto>("/proveedores", new GuardarProveedorDto("3071", "Importadora Gris", null, null, "ConsumidorFinal"));
        var buscador = new BuscadorProveedores(new ClienteApi(Admin));
        foreach (var texto in new[] { "5501", "violetas", "30-71234567-1" })
        {
            Assert.Equal([p.Id], (await buscador.BuscarAsync(texto)).Valor!.Select(c => c.Id));
        }

        Assert.Equal(["3071"], (await buscador.BuscarAsync("3071")).Valor!.Select(c => c.Codigo));
    }
}
