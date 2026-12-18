namespace ErpRepuestos.Client.Servicios;

/// <summary>Lo que el cliente necesita del servidor. Las pruebas usan una versión falsa.</summary>
public interface IClienteApi
{
    Task<ResultadoApi<Sesion>> IngresarAsync(string usuario, string clave);

    Task<ResultadoApi<Sesion>> CambiarClaveAsync(string claveActual, string claveNueva);

    void CerrarSesion();
}
