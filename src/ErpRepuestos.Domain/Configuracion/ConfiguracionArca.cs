using ErpRepuestos.Domain.Comun;

namespace ErpRepuestos.Domain.Configuracion;

/// <summary>Si las facturas piden el CAE a ARCA. Hay una sola. El certificado y su clave no se guardan en la base.</summary>
public class ConfiguracionArca : Entidad
{
    public bool PideCae { get; set; }
}

/// <summary>Homologación es el ARCA de pruebas: sus CAE no valen.</summary>
public enum AmbienteArca
{
    Homologacion = 1,
    Produccion = 2,
}
