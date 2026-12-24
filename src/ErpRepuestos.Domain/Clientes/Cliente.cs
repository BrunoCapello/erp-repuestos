using ErpRepuestos.Domain.Articulos;
using ErpRepuestos.Domain.Comun;
using ErpRepuestos.Domain.Ventas;

namespace ErpRepuestos.Domain.Clientes;

/// <summary>
/// Un cliente. Se identifica ante el usuario por <see cref="Codigo"/>, que se guarda como texto para respetar los
/// ceros adelante (los migrados conservan el suyo tal cual).
/// Cada cliente compra con una sola lista (pública o mayorista) más su descuento y su recargo, que quedan
/// cargados hasta que se cambien: el precio de cada línea es el de su lista con esos ajustes.
/// </summary>
public class Cliente : Entidad, ITitular
{
    private string codigo = "";

    /// <summary>Solo dígitos. Al asignarlo se recalcula <see cref="CodigoNumero"/>.</summary>
    public string Codigo
    {
        get => codigo;
        set
        {
            codigo = value;
            CodigoNumero = CodigoVisible.Numero(value);
        }
    }

    /// <summary>Valor numérico del código, para ordenar, filtrar por rango y calcular el próximo. No es único.</summary>
    public long CodigoNumero { get; private set; }

    public required string RazonSocial { get; set; }

    public string? NombreFantasia { get; set; }

    /// <summary>Solo los 11 números, sin guiones. Vacío para consumidores finales sin CUIT.</summary>
    public string? Cuit { get; set; }

    public CondicionIva CondicionIva { get; set; } = CondicionIva.ConsumidorFinal;

    /// <summary>DNI, para los que no tienen CUIT.</summary>
    public string? Documento { get; set; }

    public string? IngresosBrutos { get; set; }

    public string? Direccion { get; set; }

    public string? Barrio { get; set; }

    public string? Localidad { get; set; }

    public string? Provincia { get; set; }

    public string? CodigoPostal { get; set; }

    public string? Telefono { get; set; }

    public string? Celular { get; set; }

    public string? Email { get; set; }

    public DateOnly? FechaNacimiento { get; set; }

    /// <summary>Si no, no se le hacen facturas, notas de pedido ni remitos (sí notas de crédito y de débito).</summary>
    public bool Facturable { get; set; } = true;

    public ListaPrecio Lista { get; set; } = ListaPrecio.Publico;

    /// <summary>% que se descuenta sobre el precio de su lista (ej. 15 = 15 %).</summary>
    public decimal Descuento { get; set; }

    /// <summary>% que se suma sobre el precio de su lista (ej. por pagar tarde).</summary>
    public decimal Recargo { get; set; }

    /// <summary>Si puede comprar en cuenta corriente.</summary>
    public bool CuentaCorriente { get; set; }

    /// <summary>Con qué condición arranca su factura. Solo cuenta si tiene cuenta corriente: el resto va siempre de contado.</summary>
    public CondicionVenta CondicionHabitual { get; set; } = CondicionVenta.CuentaCorriente;

    /// <summary>La cuenta está frenada por ahora: se le factura solo de contado.</summary>
    public bool CuentaDeshabilitada { get; set; }

    /// <summary>La cuenta se frena sola si debe algo vencido hace más de estos días. Vacío: no se controla.</summary>
    public int? DiasVencidosMaximo { get; set; }

    /// <summary>Hasta cuánto puede deber en cuenta corriente. Vacío: sin límite.</summary>
    public decimal? LimiteCredito { get; set; }

    public string? Observaciones { get; set; }

    /// <summary>Usuario (vendedor) que atiende al cliente; la factura lo propone. Null: el que factura.</summary>
    public string? Vendedor { get; set; }

    /// <summary>En la factura no se le cambia la lista. Igual con el vendedor y el transporte.</summary>
    public bool ListaFija { get; set; }

    public bool VendedorFijo { get; set; }

    public bool TransporteFijo { get; set; }

    /// <summary>De 1 (urgente) a 9: con cuál arrancan sus notas de pedido.</summary>
    public int? PrioridadPedido { get; set; }

    /// <summary>Qué va a poder hacer en la web de clientes. Entra con su código.</summary>
    public PermisosWeb PermisosWeb { get; set; }

    /// <summary>Descuentos por rubro, marca o artículo, además del general.</summary>
    public List<DescuentoCliente> Descuentos { get; } = [];

    /// <summary>Zona de reparto o de venta. Se elige de la tabla auxiliar y se guarda el nombre.</summary>
    public string? Zona { get; set; }

    /// <summary>Con qué transporte se le manda: la factura y la nota de pedido lo proponen.</summary>
    public string? Transporte { get; set; }

    /// <summary>Última compra en el sistema anterior. Lo vendido con este sistema se busca en los comprobantes.</summary>
    public DateOnly? UltimaCompraAnterior { get; set; }

    /// <summary>Quién lo dio de alta.</summary>
    public string? UsuarioAlta { get; set; }

    /// <summary>Alta en el sistema anterior. Los cargados acá usan <see cref="Entidad.CreadoEn"/>.</summary>
    public DateOnly? AltaAnterior { get; set; }

    /// <summary>Coeficiente que se aplica al precio de lista: descuento y recargo, uno después del otro.</summary>
    public decimal Coeficiente => (1 - Descuento / 100m) * (1 + Recargo / 100m);
}

/// <summary>Condición frente al IVA: define la letra de la factura (A para inscriptos y monotributistas; B para el resto).</summary>
public enum CondicionIva
{
    ResponsableInscripto = 1,
    Monotributo = 2,
    ConsumidorFinal = 3,
    Exento = 4,
}

/// <summary>Qué puede hacer el cliente en la web.</summary>
[Flags]
public enum PermisosWeb
{
    Ninguno = 0,
    NotasPedido = 1,
    SaldoCuenta = 2,
    MovimientosCuenta = 4,
    Precios = 8,
    Stock = 16,
    Adicionales = 32,
}
