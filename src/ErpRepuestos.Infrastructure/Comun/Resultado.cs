namespace ErpRepuestos.Infrastructure.Comun;

public enum TipoFalla
{
    Validacion,
    NoEncontrado,
}

/// <summary>Resultado de una operación de negocio: un valor, o errores por campo para mostrar al usuario.</summary>
public sealed class Resultado<T>
{
    private Resultado(T? valor, TipoFalla? falla, IReadOnlyDictionary<string, string[]> errores)
    {
        Valor = valor;
        Falla = falla;
        Errores = errores;
    }

    public T? Valor { get; }

    public TipoFalla? Falla { get; }

    public IReadOnlyDictionary<string, string[]> Errores { get; }

    public bool Correcto => Falla is null;

    public static Resultado<T> Ok(T valor) => new(valor, null, new Dictionary<string, string[]>());

    public static Resultado<T> Invalido(string campo, params string[] mensajes) =>
        new(default, TipoFalla.Validacion, new Dictionary<string, string[]> { [campo] = mensajes });

    public static Resultado<T> NoEncontrado() => new(default, TipoFalla.NoEncontrado, new Dictionary<string, string[]>());
}
