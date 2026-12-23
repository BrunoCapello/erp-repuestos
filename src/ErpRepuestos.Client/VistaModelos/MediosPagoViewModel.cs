using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Tesoreria;
using ErpRepuestos.Contratos.Ventas;
using ErpRepuestos.Domain.Ventas;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>Un renglón de "Movimientos de caja": un medio de pago con sus datos.</summary>
public sealed partial class RenglonMedio(MedioPago medio) : ObservableObject
{
    public MedioPago Medio { get; } = medio;

    public string Nombre => Medio switch
    {
        MedioPago.Dolares => "Dólares",
        _ => Medio.Nombre(),
    };

    public bool EsDolares => Medio == MedioPago.Dolares;

    public bool EsTarjeta => Medio == MedioPago.Tarjeta;

    public bool EsTransferencia => Medio == MedioPago.Transferencia;

    /// <summary>En un pago a proveedor: los cheques salen de la cartera y se pueden emitir propios.</summary>
    public bool AProveedor { get; init; }

    /// <summary>Uno que entrega el cliente: se cargan sus datos.</summary>
    public bool EsCheque => Medio == MedioPago.Cheque && !AProveedor;

    /// <summary>El renglón con el botón para elegir de la cartera; los elegidos van abajo, uno por renglón.</summary>
    public bool EsElegirCartera => Medio == MedioPago.Cheque && AProveedor && Cartera is null;

    public bool EsDeCartera => Cartera is not null;

    public bool EsChequePropio => Medio == MedioPago.ChequePropio;

    public ChequeDto? Cartera { get; init; }

    public string TextoCartera => Cartera is { } c ? $"{c.Banco} {c.NumeroCompleto} · {c.FechaCheque:dd/MM/yyyy} · {c.RazonSocial}" : "";

    /// <summary>El de un cheque de la cartera no se cambia: se entrega entero.</summary>
    public bool MontoFijo => EsDeCartera;

    /// <summary>En una transferencia, la cuenta propia que se escribió en Detalle: de ahí salen la sucursal, el número y la moneda.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MonedaCuenta))]
    private CuentaBancariaDto? cuentaPropia;

    public string? MonedaCuenta => CuentaPropia is { } c ? (c.Moneda == "Dolares" ? "Dólares" : c.Moneda) : null;

    public string RotuloCuenta => AProveedor ? "Cuenta de la que sale" : "Cuenta donde entró";

    /// <summary>De qué cuenta es el cheque propio.</summary>
    [ObservableProperty]
    private CuentaBancariaDto? cuentaCheque;

    /// <summary>En un cheque del cliente: banco, sucursal y número.</summary>
    public BancoChequeViewModel? Banco { get; init; }

    public bool EsRetencion => Medio == MedioPago.Retencion;

    public bool EsSaldoAFavor => Medio == MedioPago.SaldoAFavor;

    /// <summary>Cuánto tiene a favor el cliente.</summary>
    public decimal AFavor { get; init; }

    /// <summary>Efectivo y dólares van una sola vez; de los demás puede haber varios.</summary>
    public bool SePuedeRepetir => Medio is not (MedioPago.Efectivo or MedioPago.Dolares or MedioPago.SaldoAFavor) && !(AProveedor && Medio == MedioPago.Cheque);

    /// <summary>Hay más de un renglón de este medio: el que sobra se saca con ×. Los de la cartera tienen el suyo.</summary>
    [ObservableProperty]
    private bool sePuedeQuitar;

    /// <summary>En una transferencia: lo que se escribió no es ninguna de las cuentas cargadas.</summary>
    [ObservableProperty]
    private string? aviso;

    /// <summary>Lo que se escribe: pesos, o dólares en el renglón de dólares.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Importe))]
    private decimal? monto;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Importe))]
    private decimal? cotizacion;

    /// <summary>En pesos.</summary>
    public decimal Importe => EsDolares ? CalculadoraComprobante.Redondear((Monto ?? 0) * (Cotizacion ?? 0)) : Monto ?? 0;

    /// <summary>Tarjeta y plan, cuenta o impuesto.</summary>
    [ObservableProperty]
    private string detalle = "";

    /// <summary>Cupón, número de cheque propio o de certificado.</summary>
    [ObservableProperty]
    private string numero = "";

    [ObservableProperty]
    private int? cuotas = 1;

    [ObservableProperty]
    private DateTime? fecha;

    // ---------- Más datos del cheque ----------

    [ObservableProperty]
    private bool masDatos;

    [ObservableProperty]
    private DateTime? fechaClearing;

    [ObservableProperty]
    private bool delCliente = true;

    [ObservableProperty]
    private bool electronico;

    [ObservableProperty]
    private string codigoElectronico = "";

    [ObservableProperty]
    private bool noALaOrden;

    [ObservableProperty]
    private bool cruzado;

    [ObservableProperty]
    private string cuit = "";

    [ObservableProperty]
    private string numeroCuenta = "";

    [ObservableProperty]
    private string titular = "";

    public NuevoPagoDto ADto() => Medio switch
    {
        MedioPago.Dolares => new(Medio.ToString(), Importe, MontoDolares: Monto, Cotizacion: Cotizacion),
        MedioPago.Tarjeta => new(Medio.ToString(), Importe, Detalle, Numero, Cuotas),
        MedioPago.Cheque when Cartera is { } c => new(Medio.ToString(), Importe, ChequeId: c.Id),
        MedioPago.ChequePropio => new(Medio.ToString(), Importe, Numero: Numero, Fecha: Dia(Fecha), CuentaId: CuentaCheque?.Id, Cheque: new DatosChequeDto(Electronico: Electronico)),
        MedioPago.Cheque => new(Medio.ToString(), Importe, Banco!.NombreBanco, Banco.Numero, Fecha: Dia(Fecha),
            Cheque: new DatosChequeDto(Banco.NombreSucursal, Dia(FechaClearing), DelCliente, Electronico, CodigoElectronico, NoALaOrden, Cruzado, Cuit, NumeroCuenta, Titular,
                Banco.CodigoBanco, Banco.CodigoSucursal)),
        MedioPago.Efectivo or MedioPago.SaldoAFavor => new(Medio.ToString(), Importe),
        MedioPago.Transferencia => new(Medio.ToString(), Importe, Detalle),
        _ => new(Medio.ToString(), Importe, Detalle, Numero, Fecha: Dia(Fecha)),
    };

    private static DateOnly? Dia(DateTime? fecha) => fecha is { } f ? DateOnly.FromDateTime(f) : null;
}

/// <summary>Cuánto se cargó con un medio, en pesos.</summary>
public sealed record TotalMedio(string Nombre, decimal Importe);

/// <summary>Un cheque de la cartera, para tildarlo.</summary>
public sealed partial class ChequeElegible(ChequeDto dato) : ObservableObject
{
    public ChequeDto Dato { get; } = dato;

    public bool NoALaOrden => Dato.Datos.NoALaOrden;

    /// <summary>Lo que importa saber antes de entregarlo.</summary>
    public string Condicion { get; } = string.Join(", ", new[]
    {
        dato.Datos.NoALaOrden ? "No a la orden" : null, dato.Datos.Cruzado ? "Cruzado" : null, dato.Datos.Electronico ? "Electrónico" : null,
    }.OfType<string>());

    [ObservableProperty]
    private bool marcado;
}

/// <summary>
/// "Movimientos de caja": con qué se paga. Lo comparten el cobro de una factura, la cobranza y el pago a proveedores.
/// Enter en un monto vacío carga lo que falta; con "+" se agrega otra tarjeta, transferencia, cheque o retención.
/// </summary>
public sealed partial class MediosPagoViewModel : ObservableObject
{
    private readonly bool aProveedor;
    private IApiFondos? fondos;
    private IApiCompras? compras;
    private IReadOnlyList<ChequeraDto> chequeras = [];

    public MediosPagoViewModel(bool aProveedor = false)
    {
        this.aProveedor = aProveedor;
        Reiniciar(0, null);
    }

    public static IReadOnlyList<string> TiposTarjeta { get; } = ["Débito", "Crédito"];

    public static IReadOnlyList<string> Impuestos { get; } =
        [IngresosBrutos, $"{IngresosBrutos} Buenos Aires", $"{IngresosBrutos} CABA", "IVA", "Ganancias", "SUSS"];

    private const string IngresosBrutos = "Ingresos Brutos";

    /// <summary>Las cuentas propias en pesos, para elegir dónde entró una transferencia.</summary>
    [ObservableProperty]
    private IReadOnlyList<string> cuentas = [];

    private IReadOnlyList<CuentaBancariaDto> cuentasPropias = [];

    private readonly CatalogoBancos catalogo = new();

    /// <summary>Trae las cuentas y los bancos que se ofrecen. Sin ellos igual se puede escribir.</summary>
    /// <param name="compras">Para pagarle a un proveedor: de ahí salen los cheques en cartera y las chequeras.</param>
    public async Task CargarOpcionesAsync(IApiFondos api, IApiCompras? compras = null)
    {
        fondos = api;
        this.compras = compras;
        await CargarCuentasAsync(api);
        if (!aProveedor)
        {
            await catalogo.CargarAsync(api);
        }

        if (compras is not null)
        {
            chequeras = (await compras.ChequerasParaPagarAsync()).Valor ?? [];
            EnCartera = (await compras.CarteraParaPagarAsync()).Valor?.Select(c => new ChequeElegible(c)).ToList() ?? [];
        }
    }

    private async Task CargarCuentasAsync(IApiFondos api)
    {
        if ((await api.CuentasBancariasAsync()).Valor is not { } propias)
        {
            return;
        }

        cuentasPropias = propias.Where(c => c.Moneda == "Pesos").ToList();
        var nombres = cuentasPropias.Select(c => c.Nombre).ToList();
        if (!nombres.SequenceEqual(Cuentas))
        {
            Cuentas = nombres;
        }

        foreach (var r in Renglones)
        {
            BuscarCuenta(r);
        }

        if (CuentasCheque.Count == 0)
        {
            CuentasCheque = propias.Where(c => c.EmiteCheques).ToList();
        }
    }

    /// <summary>Al pagar cambian la cartera y el próximo número de cheque: se leen de nuevo cada vez.</summary>
    public Task RefrescarAsync() => fondos is null || compras is null ? Task.CompletedTask : CargarOpcionesAsync(fondos, compras);

    // ---------- Cheques de la cartera (pago a proveedor) ----------

    /// <summary>Las que emiten cheques.</summary>
    [ObservableProperty]
    private IReadOnlyList<CuentaBancariaDto> cuentasCheque = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoCartera))]
    private IReadOnlyList<ChequeElegible> enCartera = [];

    [ObservableProperty]
    private bool mostrarCartera;

    public string TextoCartera => EnCartera.Count == 0 ? "No hay cheques en cartera" : $"Elegir de la cartera ({EnCartera.Count})";

    public decimal TotalMarcado => EnCartera.Where(c => c.Marcado).Sum(c => c.Dato.Importe);

    [RelayCommand]
    public void ElegirCartera()
    {
        if (EnCartera.Count == 0)
        {
            return;
        }

        foreach (var c in EnCartera)
        {
            c.PropertyChanged -= AlMarcarCheque;
            c.Marcado = Renglones.Any(r => r.Cartera?.Id == c.Dato.Id);
            c.PropertyChanged += AlMarcarCheque;
        }

        AlMarcarCheque(null, null);
        MostrarCartera = true;
    }

    private void AlMarcarCheque(object? sender, PropertyChangedEventArgs? e) => OnPropertyChanged(nameof(TotalMarcado));

    [RelayCommand]
    public void CerrarCartera() => MostrarCartera = false;

    /// <summary>Un renglón por cada cheque tildado, con su importe.</summary>
    [RelayCommand]
    public void AceptarCartera()
    {
        MostrarCartera = false;
        foreach (var r in Renglones.Where(r => r.EsDeCartera).ToList())
        {
            Quitar(r);
        }

        var lugar = Renglones.IndexOf(Primero(MedioPago.Cheque));
        foreach (var c in EnCartera.Where(c => c.Marcado))
        {
            Insertar(++lugar, new RenglonMedio(MedioPago.Cheque) { AProveedor = true, Cartera = c.Dato, Monto = c.Dato.Importe });
        }

        Avisar();
    }

    [RelayCommand]
    public void Quitar(RenglonMedio renglon)
    {
        renglon.PropertyChanged -= AlCambiar;
        Renglones.Remove(renglon);
        MarcarQuitables();
        Avisar();
    }

    // ---------- Cheques propios ----------

    /// <summary>El primer número libre de la cuenta que no esté ya en otro renglón.</summary>
    private void ProponerNumero(RenglonMedio renglon)
    {
        var usados = Renglones.Where(r => r != renglon && r.EsChequePropio && r.CuentaCheque?.Id == renglon.CuentaCheque?.Id)
            .Select(r => long.TryParse(r.Numero, out var n) ? n : 0).ToHashSet();
        foreach (var chequera in chequeras.Where(c => c.CuentaId == renglon.CuentaCheque?.Id && c.Proximo is not null).OrderBy(c => c.Desde))
        {
            var numero = chequera.Proximo!.Value;
            while (usados.Contains(numero))
            {
                numero++;
            }

            if (numero <= chequera.Hasta)
            {
                renglon.Numero = numero.ToString();
                renglon.Electronico = chequera.Electronica;
                return;
            }
        }

        renglon.Numero = "";
    }

    public ObservableCollection<RenglonMedio> Renglones { get; } = [];

    /// <summary>Lo que hay que juntar. Negativo en una devolución.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Diferencia))]
    private decimal total;

    public decimal Cargado => Renglones.Sum(r => r.Importe);

    public decimal Diferencia => Total - Cargado;

    /// <summary>Ya está todo asignado (los dólares pueden dejar menos de un centavo).</summary>
    public bool Cubierto => Cargado != 0 && Math.Abs(Diferencia) <= 0.009m;

    /// <summary>Lo cargado, sumado por medio ("Total efectivo", "Total cheques"...).</summary>
    public IReadOnlyList<TotalMedio> TotalesPorMedio => Renglones.GroupBy(r => r.Nombre).Select(g => new TotalMedio(g.Key, g.Sum(r => r.Importe))).ToList();

    /// <summary>Enter en un monto cuando ya está todo asignado.</summary>
    public event Action? Completo;

    /// <summary>Vacía todo y arranca con un renglón de cada medio.</summary>
    /// <param name="aFavor">Lo que el cliente tiene a favor, para usarlo en este cobro.</param>
    public void Reiniciar(decimal total, decimal? cotizacion, decimal aFavor = 0)
    {
        foreach (var r in Renglones)
        {
            r.PropertyChanged -= AlCambiar;
        }

        Renglones.Clear();
        MostrarCartera = false;
        MedioPago[] medios = aProveedor
            ? [MedioPago.Efectivo, MedioPago.Transferencia, MedioPago.Cheque, MedioPago.ChequePropio]
            : [MedioPago.Efectivo, MedioPago.Tarjeta, MedioPago.Transferencia, MedioPago.Cheque];
        foreach (var medio in total < 0 ? medios : [.. medios, MedioPago.Retencion]) // en una devolución no hay retenciones
        {
            Insertar(Renglones.Count, new RenglonMedio(medio)
            {
                AProveedor = aProveedor, Detalle = ImpuestoHabitual(medio), Banco = NuevoBanco(medio),
            });
        }

        if (total > 0 && aFavor > 0)
        {
            Insertar(Renglones.Count, new RenglonMedio(MedioPago.SaldoAFavor) { AFavor = aFavor });
        }

        // Los dólares no se usan: van al final y no se cargan desde acá.
        Insertar(Renglones.Count, new RenglonMedio(MedioPago.Dolares) { AProveedor = aProveedor, Cotizacion = cotizacion });

        if (aProveedor && CuentasCheque.Count > 0)
        {
            var propio = Primero(MedioPago.ChequePropio);
            propio.Fecha = DateTime.Today;
            propio.CuentaCheque = CuentasCheque[0];
        }

        Total = total;
        Avisar();
        if (total != 0 && fondos is not null && !aProveedor)
        {
            _ = CargarCuentasAsync(fondos); // por si se cargó una cuenta después de abrir la pantalla
        }
    }

    /// <summary>Lo que retiene un cliente es casi siempre Ingresos Brutos.</summary>
    private string ImpuestoHabitual(MedioPago medio) => medio == MedioPago.Retencion && !aProveedor ? IngresosBrutos : "";

    private BancoChequeViewModel? NuevoBanco(MedioPago medio) => medio == MedioPago.Cheque && !aProveedor ? new BancoChequeViewModel(catalogo) : null;

    /// <summary>El primer renglón de un medio.</summary>
    public RenglonMedio Primero(MedioPago medio) => Renglones.First(r => r.Medio == medio);

    [RelayCommand]
    public void Agregar(RenglonMedio renglon)
    {
        var nuevo = new RenglonMedio(renglon.Medio) { AProveedor = aProveedor, Detalle = ImpuestoHabitual(renglon.Medio), Banco = NuevoBanco(renglon.Medio) };
        Insertar(Renglones.IndexOf(renglon) + 1, nuevo);
        if (nuevo.EsChequePropio)
        {
            (nuevo.Fecha, nuevo.CuentaCheque) = (renglon.Fecha, renglon.CuentaCheque);
        }
    }

    /// <summary>
    /// La opción con la que se completa lo escrito ("merc": Mercado Pago; "deb": Débito). La cuenta también se encuentra
    /// por el banco o el número, aunque se llame de otra forma. Null: no hay ninguna.
    /// </summary>
    public string? Sugerir(RenglonMedio renglon, string? texto)
    {
        if (renglon.EsTransferencia)
        {
            return Sugerencias.Mejor(Cuentas, texto, c => c)
                ?? Sugerencias.Mejor(cuentasPropias, texto, c => $"{c.Banco} {c.Sucursal} {c.Numero}")?.Nombre;
        }

        var opciones = renglon.EsTarjeta ? TiposTarjeta : renglon.EsRetencion ? Impuestos : [];
        return Sugerencias.Mejor(opciones, texto, o => o);
    }

    private void BuscarCuenta(RenglonMedio renglon)
    {
        if (renglon.EsTransferencia)
        {
            renglon.CuentaPropia = cuentasPropias.FirstOrDefault(c => c.Nombre.Equals(renglon.Detalle?.Trim(), StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>El segundo Enter: con todo asignado, cierra (desde cualquier monto, también uno vacío); si no, con el monto vacío carga lo que falta.</summary>
    /// <returns>false si no hizo nada (sigue al campo que viene).</returns>
    public bool Enter(RenglonMedio renglon)
    {
        if (Cubierto)
        {
            Completo?.Invoke();
            return true;
        }

        if (renglon.Monto is null or 0)
        {
            Completar(renglon);
            return true;
        }

        return false;
    }

    public void Completar(RenglonMedio renglon)
    {
        if (Diferencia == 0)
        {
            return;
        }

        if (renglon.EsSaldoAFavor)
        {
            renglon.Monto = Math.Clamp(Diferencia, 0, renglon.AFavor);
        }
        else if (!renglon.EsDolares)
        {
            renglon.Monto = Diferencia;
        }
        else if (renglon.Cotizacion is > 0)
        {
            renglon.Monto = Math.Round(Diferencia / renglon.Cotizacion.Value, 2, MidpointRounding.AwayFromZero);
        }
    }

    public IReadOnlyList<NuevoPagoDto> Pagos() => Renglones.Where(r => r.Monto is not (null or 0)).Select(r => r.ADto()).ToList();

    private void Insertar(int indice, RenglonMedio renglon)
    {
        renglon.PropertyChanged += AlCambiar;
        Renglones.Insert(indice, renglon);
        MarcarQuitables();
    }

    private void MarcarQuitables()
    {
        foreach (var r in Renglones)
        {
            r.SePuedeQuitar = r.SePuedeRepetir && Renglones.Count(x => x.Medio == r.Medio) > 1;
        }
    }

    /// <summary>Al salir de la cuenta de una transferencia: si lo escrito no es ninguna, se avisa (igual se puede seguir).</summary>
    public void ControlarCuenta(RenglonMedio renglon) =>
        renglon.Aviso = !renglon.EsTransferencia || string.IsNullOrWhiteSpace(renglon.Detalle) || renglon.CuentaPropia is not null ? null
            : Cuentas.Count == 0 ? "No hay cuentas cargadas: por eso no se completa. Se cargan en Bancos y cheques > Bancos > Cuentas bancarias."
            : $"No hay ninguna cuenta que coincida con \"{renglon.Detalle.Trim()}\". Las que hay: {string.Join(", ", Cuentas)}.";

    private void AlCambiar(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(RenglonMedio.Importe))
        {
            Avisar();
        }
        else if (e.PropertyName == nameof(RenglonMedio.Detalle))
        {
            ((RenglonMedio)sender!).Aviso = null;
            BuscarCuenta((RenglonMedio)sender!);
        }
        else if (e.PropertyName == nameof(RenglonMedio.CuentaCheque))
        {
            ProponerNumero((RenglonMedio)sender!);
        }
    }

    private void Avisar()
    {
        OnPropertyChanged(nameof(Cargado));
        OnPropertyChanged(nameof(Diferencia));
        OnPropertyChanged(nameof(TotalesPorMedio));
    }
}
