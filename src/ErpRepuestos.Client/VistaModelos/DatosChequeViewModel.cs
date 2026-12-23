using CommunityToolkit.Mvvm.ComponentModel;
using ErpRepuestos.Client.Servicios;
using ErpRepuestos.Contratos.Tesoreria;
using ErpRepuestos.Contratos.Ventas;

namespace ErpRepuestos.Client.VistaModelos;

/// <summary>El formulario de un cheque de terceros: para corregirlo o para ingresar uno anterior al sistema.</summary>
public sealed partial class DatosChequeViewModel : ObservableObject
{
    public DatosChequeViewModel(CatalogoBancos catalogo, ChequeDto? cheque = null)
    {
        Id = cheque?.Id;
        Banco = new BancoChequeViewModel(catalogo, cheque);
        if (cheque is null)
        {
            return;
        }

        var d = cheque.Datos;
        importe = cheque.Importe;
        fechaIngreso = cheque.FechaIngreso.ToDateTime(TimeOnly.MinValue);
        fechaCheque = cheque.FechaCheque.ToDateTime(TimeOnly.MinValue);
        fechaClearing = d.FechaClearing.AFecha();
        (delCliente, electronico, codigoElectronico) = (d.DelCliente, d.Electronico, d.CodigoElectronico ?? "");
        (noALaOrden, cruzado, cuit, numeroCuenta, titular) = (d.NoALaOrden, d.Cruzado, d.Cuit ?? "", d.NumeroCuenta ?? "", d.Titular ?? "");
        observaciones = cheque.Observaciones ?? "";
    }

    /// <summary>null: es un ingreso.</summary>
    public Guid? Id { get; }

    public bool EsNuevo => Id is null;

    /// <summary>Banco, sucursal y número.</summary>
    public BancoChequeViewModel Banco { get; }

    /// <summary>Solo se carga al ingresarlo: después es parte del cobro.</summary>
    [ObservableProperty]
    private decimal? importe;

    [ObservableProperty]
    private DateTime? fechaIngreso = DateTime.Today;

    [ObservableProperty]
    private DateTime? fechaCheque;

    [ObservableProperty]
    private DateTime? fechaClearing;

    [ObservableProperty]
    private bool delCliente;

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

    [ObservableProperty]
    private string observaciones = "";

    public GuardarChequeDto ADto() => new(Banco.NombreBanco, Banco.Numero, FechaCheque.ADia()!.Value,
        new DatosChequeDto(Banco.NombreSucursal, FechaClearing.ADia(), DelCliente, Electronico, CodigoElectronico, NoALaOrden, Cruzado, Cuit, NumeroCuenta, Titular,
            Banco.CodigoBanco, Banco.CodigoSucursal), Observaciones);
}
