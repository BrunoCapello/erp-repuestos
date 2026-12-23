using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Client.VistaModelos;
using ErpRepuestos.Contratos.Tesoreria;
using ErpRepuestos.Domain.Ventas;

namespace ErpRepuestos.Tests;

/// <summary>Las pantallas de cheques, bancos y caja contra la API real.</summary>
public sealed class PantallaFondosPruebas(BaseDeDatosDePrueba bd) : PruebasConApi(bd)
{
    private ClienteApi Cliente => new(Admin);

    private async Task<CuentaBancariaDto> CuentaAsync(string nombre)
    {
        var vm = new CuentasBancariasViewModel(Cliente);
        await vm.IniciarAsync();
        var cuentas = vm.Cuentas;
        Assert.Contains("Galicia", cuentas.Bancos);
        cuentas.NuevoCommand.Execute(null);
        (cuentas.Banco, cuentas.Numero, cuentas.Nombre, cuentas.EmiteCheques) = ("Galicia", "1-" + nombre, nombre, true);
        await cuentas.GuardarCommand.ExecuteAsync(null);
        Assert.Null(cuentas.Error);

        var chequeras = vm.Chequeras;
        while (chequeras.Ocupado) // guardar la cuenta actualiza sola la otra solapa; "Nuevo" se habilita al terminar
        {
            await Task.Delay(10, Ct);
        }

        chequeras.NuevoCommand.Execute(null);
        chequeras.Cuenta = chequeras.Cuentas.Single(c => c.Nombre == nombre);
        (chequeras.Numero, chequeras.Desde, chequeras.Hasta) = ("1", 1, 10);
        await chequeras.GuardarCommand.ExecuteAsync(null);
        Assert.Null(chequeras.Error);
        Assert.Equal(1, chequeras.Seleccionado!.Proximo);
        return cuentas.Seleccionado!;
    }

    [Fact]
    public async Task Cartera_ingresar_modificar_depositar_y_rechazar()
    {
        var cuenta = await CuentaAsync("Cuenta de la cartera");
        var cliente = await ClienteAsync("Taller de cartera", "Monotributo", cuentaCorriente: true);
        var vm = new CarteraChequesViewModel(Cliente, Cliente.CuentasClientes);
        await vm.IniciarAsync();
        Assert.False(vm.PedirDepositoCommand.CanExecute(null));

        foreach (var (numero, importe) in new[] { ("501", 100m), ("502", 250m) })
        {
            vm.Nuevo();
            vm.Buscador.Texto = cliente.Codigo;
            await vm.Buscador.BuscarAsync();
            (vm.Datos.Banco.Banco, vm.Datos.Banco.Numero, vm.Datos.Importe, vm.Datos.FechaCheque) = ("Macro", numero, importe, DateTime.Today);
            await vm.GuardarDatosAsync();
            Assert.Null(vm.ErrorFormulario);
            Assert.False(vm.EnDatos);
        }

        Assert.Equal([100m, 350m], vm.Filas.Select(f => f.Acumulado));
        vm.Seleccionada = vm.Filas[0];
        vm.Modificar();
        Assert.Equal(DateTime.Today, vm.Datos.FechaIngreso);
        vm.Datos.Titular = "Titular inventado";
        await vm.GuardarDatosAsync();
        Assert.Contains("Titular inventado", vm.TextoSeleccionado);

        vm.Filas[0].Marcado = vm.Filas[1].Marcado = true;
        Assert.StartsWith("2 marcados", vm.TextoMarcados);
        vm.PedirDeposito();
        vm.CuentaDeposito = vm.Cuentas.Single(c => c.Id == cuenta.Id);
        await vm.DepositarAsync();
        Assert.Contains("Depositado en Cuenta de la cartera", vm.Mensaje);
        Assert.Empty(vm.Filas);

        vm.Estado = CarteraChequesViewModel.Estados.Single(e => e.Valor == "Depositado");
        await vm.BuscarAsync();
        vm.Seleccionada = vm.Filas.Single(f => f.Dato.Numero == "502");
        vm.PedirRechazo();
        await vm.RechazarAsync();
        Assert.True(vm.EnRechazo); // falta el motivo
        vm.Motivo = "Sin fondos";
        await vm.RechazarAsync();
        Assert.Null(vm.Formulario);

        var rechazados = new CarteraChequesViewModel(Cliente, Cliente.CuentasClientes, rechazados: true);
        await rechazados.IniciarAsync();
        Assert.Equal("502", Assert.Single(rechazados.Filas).Dato.Numero);
        await rechazados.DeshacerRechazoAsync();
        Assert.Empty(rechazados.Filas);
    }

    [Fact]
    public async Task Cheques_propios_sugiere_el_numero_y_se_debita()
    {
        await CuentaAsync("Cuenta de propios");
        var vm = new ChequesPropiosViewModel(Cliente);
        await vm.IniciarAsync();
        vm.Cuenta = vm.Cuentas.Single(c => c.Nombre == "Cuenta de propios");
        await vm.NuevoAsync();
        Assert.Equal(1, vm.Numero);
        await vm.EmitirAsync();
        Assert.NotNull(vm.ErrorFormulario);
        (vm.Importe, vm.ANombreDe) = (700, "Servicio inventado");
        await vm.EmitirAsync();
        Assert.Null(vm.ErrorFormulario);
        await vm.NuevoAsync();
        Assert.Equal(2, vm.Numero);
        vm.Cancelar();

        vm.CuentaFiltro = vm.Cuentas.Single(c => c.Nombre == "Cuenta de propios");
        await vm.BuscarAsync();
        Assert.Equal(700m, vm.Total);
        vm.PedirDebito();
        await vm.DebitarAsync();
        Assert.Empty(vm.Filas);
        vm.Solapa = 1;
        await vm.BuscarAsync();
        Assert.True(vm.PuedeVolver);
    }

    [Fact]
    public async Task Caja_carga_a_mano_y_el_cobro_ofrece_las_cuentas()
    {
        var cuenta = await CuentaAsync("Cuenta para la caja");
        var caja = new MovimientosFondosViewModel(Cliente, caja: true, puedeCargar: true);
        await caja.IniciarAsync();
        var antes = caja.Resultado!.Saldo;
        caja.Nuevo();
        (caja.Concepto, caja.Importe) = ("Yerba", 30);
        await caja.GuardarAsync();
        Assert.Equal(antes - 30, caja.Resultado.Saldo);

        caja.Nuevo();
        caja.Tipo = caja.Tipos.Single(t => t.Valor == "Deposito");
        Assert.True(caja.PideCuenta);
        (caja.CuentaPase, caja.Importe) = (caja.Cuentas.Single(c => c.Id == cuenta.Id), 70);
        await caja.GuardarAsync();
        Assert.Equal(antes - 100, caja.Resultado.Saldo);

        var banco = new MovimientosFondosViewModel(Cliente, caja: false, puedeCargar: true);
        await banco.IniciarAsync();
        banco.Cuenta = banco.Cuentas.Single(c => c.Id == cuenta.Id);
        await banco.BuscarAsync();
        Assert.Equal(70m, banco.Resultado!.Saldo);
        banco.Seleccionado = banco.Filas[0];
        Assert.True(banco.PuedeAnular);
        await banco.AnularAsync();
        await caja.BuscarAsync();
        Assert.Equal(antes - 30, caja.Resultado.Saldo);

        var medios = new MediosPagoViewModel();
        await medios.CargarOpcionesAsync(Cliente);
        Assert.Contains("Cuenta para la caja", medios.Cuentas);

        // Lo que se empieza a escribir se completa: la cuenta por su nombre, el banco o el número; la tarjeta es débito o crédito.
        var transferencia = medios.Primero(MedioPago.Transferencia);
        Assert.Equal("Cuenta para la caja", medios.Sugerir(transferencia, "para la"));
        Assert.Equal("Cuenta para la caja", medios.Sugerir(transferencia, cuenta.Numero));
        Assert.Null(medios.Sugerir(transferencia, "no existe"));
        Assert.Null(medios.Sugerir(transferencia, " "));
        transferencia.Detalle = "Cuenta para la caja";
        Assert.Equal((cuenta.Id, "Pesos"), (transferencia.CuentaPropia!.Id, transferencia.MonedaCuenta));
        transferencia.Detalle = "Cuenta para";
        Assert.Null(transferencia.CuentaPropia);
        var tarjeta = medios.Primero(MedioPago.Tarjeta);
        Assert.Equal(["Débito", "Crédito", null], new[] { "deb", "CREDITO", "merc" }.Select(t => medios.Sugerir(tarjeta, t)));

        // Si no hay ninguna cuenta que coincida, avisa en vez de quedarse callado.
        transferencia.Detalle = "no existe";
        medios.ControlarCuenta(transferencia);
        Assert.NotNull(transferencia.Aviso);
        transferencia.Detalle = "Cuenta para la caja";
        medios.ControlarCuenta(transferencia);
        Assert.Null(transferencia.Aviso);

        // Los dólares van al final. Un renglón agregado se puede sacar; el único de un medio, no.
        Assert.Equal(MedioPago.Dolares, medios.Renglones[^1].Medio);
        Assert.False(tarjeta.SePuedeQuitar);
        medios.Agregar(tarjeta);
        Assert.Equal([true, true], medios.Renglones.Where(r => r.EsTarjeta).Select(r => r.SePuedeQuitar));
        medios.Quitar(medios.Renglones.Last(r => r.EsTarjeta));
        Assert.False(Assert.Single(medios.Renglones, r => r.EsTarjeta).SePuedeQuitar);
    }
}
