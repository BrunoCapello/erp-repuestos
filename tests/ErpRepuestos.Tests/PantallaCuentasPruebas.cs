using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;
using ErpRepuestos.Contratos.Clientes;
using ErpRepuestos.Domain.Ventas;

namespace ErpRepuestos.Tests;

/// <summary>Las pantallas de cuenta corriente contra la API real.</summary>
public sealed class PantallaCuentasPruebas(BaseDeDatosDePrueba bd) : PruebasConApi(bd)
{
    private ICuentas Cuentas => new ClienteApi(Admin).CuentasClientes;

    private async Task<ClienteDto> DeudorAsync(string nombre, params int[] antiguedad)
    {
        var articulo = await ArticuloAsync("Articulo de " + nombre);
        var cliente = await ClienteAsync(nombre, "Monotributo", cuentaCorriente: true);
        foreach (var dias in antiguedad)
        {
            await ConfirmarAsync(new("Factura", cliente.Id, [new(articulo.Id, 1)], [], CondicionVenta: "CuentaCorriente",
                Fecha: DateOnly.FromDateTime(DateTime.Today).AddDays(-dias)));
        }

        return cliente;
    }

    [Fact]
    public async Task Se_elige_el_cliente_se_marca_que_paga_y_se_cobra_con_dos_medios()
    {
        var cliente = await DeudorAsync("Taller de la pantalla", 40, 5);
        var vm = new CuentaCorrienteViewModel(Cuentas, () => Task.FromResult<decimal?>(1000m), puedeCobrar: true);
        var focos = new List<string>();
        vm.FocoPedido += (campo, r) => focos.Add($"{campo} {(r is null ? "" : vm.Renglones.IndexOf(r))}".Trim());
        Assert.False(vm.CobrarCommand.CanExecute(null));

        vm.Buscador.Codigo = cliente.Codigo;
        await vm.Buscador.BuscarCodigoAsync();
        Assert.Equal([true, false], vm.Renglones.Select(r => r.Vencido));

        vm.EnterEnPago(vm.Renglones[0]); // vacío: carga todo
        Assert.Equal(2420m, vm.Renglones[0].Pago);
        vm.EnterEnPago(vm.Renglones[0]); // con importe: pasa al que sigue
        vm.Renglones[1].Pago = 3000;
        await vm.CobrarAsync();
        Assert.False(vm.MostrarCobro);
        Assert.Contains("no pueden superar", vm.Error);

        vm.Renglones[1].Pago = 1000;
        vm.Renglones[1].Descuento = 20;
        Assert.Equal((3420m, 3440m), (vm.TotalPago, vm.TotalAplicado));
        await vm.CobrarAsync();
        Assert.True(vm.MostrarCobro);
        Assert.Equal(["Pago 0", "Pago 0", "Pago 1", "Pago 1", "Cobro"], focos);

        vm.Medios.Primero(MedioPago.Efectivo).Monto = 420;
        await vm.ConfirmarCobroAsync();
        Assert.Contains("Falta asignar", vm.Error);
        var cheque = vm.Medios.Primero(MedioPago.Cheque);
        (cheque.Detalle, cheque.Numero, cheque.Fecha) = ("Banco de prueba", "00000001", DateTime.Today.AddDays(30));
        vm.Medios.Completar(cheque);
        await vm.ConfirmarCobroAsync();
        Assert.Null(vm.Error);
        Assert.Equal(1400m, Assert.Single(vm.Renglones).Dato.Deuda);
        Assert.Equal((1400m, 3000m, 4400m), (vm.Cuenta!.TotalComprobantes, vm.Cuenta.TotalCheques, vm.Cuenta.TotalDeuda));
    }

    [Fact]
    public async Task Sin_elegir_facturas_el_pago_cancela_primero_la_que_vence_antes()
    {
        var cliente = await DeudorAsync("Mecanica parcial", 0);
        var a = await ArticuloAsync("Farol del parcial", costo: 1000);
        await StockAsync(a.Id, 5);
        var hoy = DateOnly.FromDateTime(DateTime.Today);
        await ConfirmarAsync(new NuevoComprobanteDto("Factura", cliente.Id, [new NuevoItemDto(a.Id, 1)], [new("CuentaCorriente", 2420)], FechaVencimiento: hoy.AddDays(5)));
        var vm = new CuentaCorrienteViewModel(Cuentas, () => Task.FromResult<decimal?>(null), puedeCobrar: true);
        await vm.Buscador.ElegirAsync(new(cliente.Id, cliente.Codigo, cliente.RazonSocial, null));
        var pronto = vm.Renglones.Single(r => r.PorVencer);
        var lejos = vm.Renglones.Single(r => r != pronto);
        Assert.Equal(-30, lejos.Dato.DiasVencido); // sin cargar el vencimiento son 30 días

        // Doble Enter no carga nada: no se sabe cuánto paga.
        await vm.CobrarAsync();
        var efectivo = vm.Medios.Primero(MedioPago.Efectivo);
        vm.Medios.Enter(efectivo);
        vm.Medios.Enter(efectivo);
        Assert.Null(efectivo.Monto);

        efectivo.Monto = 3000;
        vm.ActualizarPagos();
        Assert.Equal((2420m, 580m, 0m), (pronto.Pago, lejos.Pago, vm.Medios.Diferencia));
        efectivo.Monto = 2000; // corrige: paga menos
        vm.ActualizarPagos();
        Assert.Equal((2000m, null, 0m), (pronto.Pago, lejos.Pago, vm.Medios.Diferencia));
        await vm.ConfirmarCobroAsync();
        Assert.Null(vm.Error);
        Assert.Equal([420m, 2420m], vm.Renglones.Select(r => r.Dato.Deuda).Order());

        // Lo que supera toda la deuda queda a cuenta.
        await vm.CobrarAsync();
        var transferencia = vm.Medios.Primero(MedioPago.Transferencia);
        transferencia.Monto = 3000;
        transferencia.Detalle = "Banco Demo";
        transferencia.Numero = "123";
        await vm.ConfirmarCobroAsync();
        Assert.Null(vm.Error);
        Assert.Contains($"{160m:C2} a cuenta", vm.Mensaje);
        Assert.Equal(-160m, Assert.Single(vm.Renglones).Dato.Deuda);
    }

    [Fact]
    public async Task Pago_a_cuenta_planilla_de_cobros_y_anulacion()
    {
        var cliente = await DeudorAsync("Mecanica a cuenta", 0);
        var vm = new CuentaCorrienteViewModel(Cuentas, () => Task.FromResult<decimal?>(null), puedeCobrar: true);
        await vm.Buscador.ElegirAsync(new(cliente.Id, cliente.Codigo, cliente.RazonSocial, null));
        await vm.CobrarAsync();
        vm.Medios.Primero(MedioPago.Efectivo).Monto = 500;
        await vm.ConfirmarCobroAsync();
        Assert.Contains("Saldo pendiente", vm.Mensaje);
        Assert.Equal(1920m, vm.Cuenta!.TotalComprobantes);
        Assert.Equal((500m, 1920m), (Assert.Single(vm.Renglones).Dato.Pagado, vm.Renglones[0].Dato.Deuda)); // bajó la factura, no quedó un crédito suelto

        var planilla = new PlanillaCobrosViewModel(Cuentas, puedeAnular: true) { RazonSocial = "Mecanica a cuenta" };
        await planilla.BuscarAsync();
        Assert.Equal(500m, planilla.Totales.Efectivo);
        await planilla.AbrirAsync();
        planilla.PedirAnular();
        await planilla.AnularAsync();
        Assert.NotNull(planilla.Error); // falta el motivo
        planilla.MotivoAnulacion = "Se cargó al cliente equivocado";
        await planilla.AnularAsync();
        Assert.False(planilla.PuedeAnular);
        await planilla.VolverAsync();
        Assert.Empty(planilla.Filas);

        await vm.ActualizarAsync();
        Assert.Equal(2420m, vm.Cuenta.TotalComprobantes);
    }

    [Fact]
    public async Task Deudas_totales_abre_la_cuenta_y_el_buscador_despliega_las_coincidencias()
    {
        var uno = await DeudorAsync("Zeta Motos Norte", 100);
        await DeudorAsync("Zeta Motos Sur", 0);
        var deudas = new DeudasViewModel(Cuentas) { Texto = "zeta motos" };
        await deudas.BuscarAsync();
        Assert.Equal((4840m, 2420m, 2420m), (deudas.TotalSaldo, deudas.TotalVencido, deudas.TotalPorVencer));
        CuentaElegida? pedida = null;
        deudas.CuentaPedida += c => pedida = c;
        deudas.Seleccionada = deudas.Filas.Single(f => f.Codigo == uno.Codigo);
        Assert.Equal(2420m, deudas.Seleccionada.Hasta90);
        deudas.AbrirCuenta();
        Assert.Equal(uno.Id, pedida!.Id);

        var movimientos = new MovimientosCuentaViewModel(Cuentas);
        movimientos.Buscador.RazonSocial = "zeta motos";
        await movimientos.Buscador.BuscarTextoAsync();
        Assert.True(movimientos.Buscador.MostrarCoincidencias);
        Assert.Equal(2, movimientos.Buscador.Coincidencias.Count);
        await movimientos.Buscador.ElegirAsync(pedida);
        Assert.Equal(2420m, movimientos.Resultado!.SaldoFinal);
    }
}
