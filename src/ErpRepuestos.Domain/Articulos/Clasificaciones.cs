using ErpRepuestos.Domain.Comun;

namespace ErpRepuestos.Domain.Articulos;

/// <summary>Agrupación principal de artículos (ej. Motor, Frenos, Eléctrico).</summary>
public class Rubro : Entidad, IClasificacion
{
    public required string Nombre { get; set; }
}

/// <summary>Segunda agrupación, independiente del rubro (ej. Juntas, Rulemanes). Sirve para filtros y cambios de costo masivos.</summary>
public class Familia : Entidad, IClasificacion
{
    public required string Nombre { get; set; }
}

/// <summary>Marca del repuesto o del fabricante.</summary>
public class Marca : Entidad, IClasificacion
{
    public required string Nombre { get; set; }
}

/// <summary>Tablas simples de nombre único (rubros, familias, marcas): se administran todas igual.</summary>
public interface IClasificacion
{
    Guid Id { get; }

    string Nombre { get; set; }

    bool Activo { get; }
}
