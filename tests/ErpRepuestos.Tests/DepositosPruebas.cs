using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;
using ErpRepuestos.Contratos.Configuracion;
using ErpRepuestos.Contratos.Inventario;
using ErpRepuestos.Contratos.Tesoreria;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Ventas;

namespace ErpRepuestos.Tests;

/// <summary>Depósitos, puntos de venta y numeración.</summary>
public sealed class DepositosPruebas(BaseDeDatosDePrueba bd) : PruebasConApi(bd)
{
    private const string Depositos = "/configuracion/depositos";
    private const string Puntos = "/configuracion/puntos-venta";

    [Fact]
    public async Task Hay_un_solo_deposito_principal_y_no_se_da_de_baja_con_stock()
    {
        var central = Assert.Single(await LeerAsync<List<DepositoFichaDto>>(Depositos), d => d.Principal);
        await RechazaAsync($"{Depositos}/{central.Id}", new GuardarDepositoDto(central.Nombre), "principal", put: true);
        await RechazaAsync($"{Depositos}/{central.Id}/activo?valor=false", null, "principal", put: true);
        await RechazaAsync(Depositos, new GuardarDepositoDto(central.Nombre.ToUpper()), "Ya hay un dep");

        var fondo = await EnviarAsync<DepositoFichaDto>(Depositos, new GuardarDepositoDto(" Zona fondo ", "Calle Falsa 456", Principal: true));
        Assert.Equal(("Zona fondo", true), (fondo.Nombre, fondo.Principal));
        Assert.Single(await LeerAsync<List<DepositoFichaDto>>(Depositos), d => d.Principal);
        Assert.Equal(fondo.Id, (await LeerAsync<List<DepositoDto>>("/depositos"))[0].Id); // el principal se propone primero

        var articulo = await ArticuloAsync("Bujia del fondo");
        await StockAsync(articulo.Id, 5);
        var cliente = await ClienteAsync("Cliente del fondo");
        await ConfirmarAsync(new NuevoComprobanteDto("Factura", cliente.Id, [new NuevoItemDto(articulo.Id, 2)], [Efectivo(4840)]));
        Assert.Equal(3, (await LeerAsync<List<DepositoFichaDto>>(Depositos)).Single(d => d.Id == fondo.Id).Unidades);

        await EnviarAsync<DepositoFichaDto>($"{Depositos}/{central.Id}", new GuardarDepositoDto(central.Nombre, null, true), put: true);
        await RechazaAsync($"{Depositos}/{fondo.Id}/activo?valor=false", null, "tiene stock", put: true);
        await EnviarAsync<object>("/stock/ajustes", new NuevoAjusteStockDto(articulo.Id, fondo.Id, "Egreso", 3, "AjusteManual"));
        Assert.False((await EnviarAsync<DepositoFichaDto>($"{Depositos}/{fondo.Id}/activo?valor=false", null!, put: true)).Activo);
        Assert.DoesNotContain(await LeerAsync<List<DepositoDto>>("/depositos"), d => d.Id == fondo.Id);
        await RechazaAsync($"{Depositos}/{fondo.Id}", new GuardarDepositoDto("Zona fondo", null, true), "de baja", put: true);
    }

    [Fact]
    public async Task La_numeracion_sigue_desde_el_numero_cargado_y_no_vuelve_atras()
    {
        var articulo = await ArticuloAsync("Bujia numerada");
        await StockAsync(articulo.Id, 50);
        var cliente = await ClienteAsync("Cliente numerado", cuentaCorriente: true, condicion: "Monotributo");
        Task<ComprobanteDto> Factura() => ConfirmarAsync(new NuevoComprobanteDto("Factura", cliente.Id, [new NuevoItemDto(articulo.Id, 1)], [Efectivo(2420)]));

        var guardado = await EnviarAsync<PuntoVentaDto>($"{Puntos}/Blanco", new GuardarPuntoVentaDto(7,
            [new("Factura", "B", 15321), new("Recibo", "X", 900)]), put: true);
        Assert.Equal((7, 15321L), (guardado.Numero, guardado.Numeraciones.Single(n => n.Nombre == "Factura B").Proximo));
        Assert.Equal((7, 15321L), ((await Factura()) is var f ? (f.PuntoVenta, f.Numero) : default));
        Assert.Equal(15322, (await Factura()).Numero);
        var recibo = await EnviarAsync<ReciboDto>("/recibos", new NuevoReciboDto(cliente.Id, [], [Efectivo(100)]));
        Assert.EndsWith("0007-00000900", recibo.NumeroCompleto);

        await RechazaAsync($"{Puntos}/Blanco", new GuardarPuntoVentaDto(7, [new("Factura", "B", 15322)]), "ya se emitió", put: true);
        await RechazaAsync($"{Puntos}/Blanco", new GuardarPuntoVentaDto(0, []), "punto de venta", put: true);
        var negro = await LeerAsync<PuntoVentaDto>($"{Puntos}/Negro");
        await RechazaAsync($"{Puntos}/Blanco", new GuardarPuntoVentaDto(negro.Numero, []), "mismo punto", put: true);
        Assert.Contains("Próximo número de Factura B", await Admin.GetStringAsync("/auditoria?entidad=PuntoVentaCircuito", Ct));

        // Dos facturas a la vez nunca toman el mismo número.
        var juntas = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Factura()));
        Assert.Equal(5, juntas.Select(c => c.Numero).Distinct().Count());
    }

    [Fact]
    public async Task Las_pantallas_guardan_y_muestran_los_errores()
    {
        var api = new ClienteApi(Admin);
        var depositos = new DepositosViewModel(api);
        await depositos.IniciarAsync();
        Assert.True(depositos.Principal);
        depositos.NuevoCommand.Execute(null);
        depositos.Nombre = "Altillo";
        await depositos.GuardarCommand.ExecuteAsync(null);
        Assert.Equal(("Altillo", "Depósito guardado."), (depositos.Seleccionado?.Nombre, depositos.Mensaje));
        await depositos.ConfirmarCommand.ExecuteAsync(null);
        Assert.DoesNotContain(depositos.Items, d => d.Nombre == "Altillo");
        depositos.MostrarInactivos = true;
        depositos.Busqueda = "alti";
        Assert.Equal((false, true), (depositos.VeEliminar, depositos.VeReactivar));

        var puntos = new PuntosVentaViewModel(api);
        await puntos.IniciarAsync();
        var negro = puntos.Paneles[1];
        Assert.Contains(negro.Numeraciones, n => n.Nombre == "Presupuesto B");
        Assert.DoesNotContain(negro.Numeraciones, n => n.Nombre == "Remito");
        negro.Numeraciones.Single(n => n.Nombre == "Presupuesto B").Proximo = "500";
        await negro.GuardarAsync();
        Assert.Null(negro.Error);
        Assert.Equal("500", negro.Numeraciones.Single(n => n.Nombre == "Presupuesto B").Proximo);
        negro.Numeraciones[0].Proximo = "abc";
        await negro.GuardarAsync();
        Assert.Contains("Presupuesto A", negro.Error);
    }
}
