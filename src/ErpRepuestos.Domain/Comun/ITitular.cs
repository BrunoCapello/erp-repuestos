namespace ErpRepuestos.Domain.Comun;

/// <summary>Un cliente o un proveedor: lo que hace falta para encontrarlo con la barra de búsqueda.</summary>
public interface ITitular
{
    Guid Id { get; }

    string Codigo { get; }

    long CodigoNumero { get; }

    string RazonSocial { get; }

    string? NombreFantasia { get; }

    string? Cuit { get; }
}
