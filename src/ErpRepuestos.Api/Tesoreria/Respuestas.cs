using ErpRepuestos.Infrastructure.Comun;

namespace ErpRepuestos.Api.Tesoreria;

internal static class Respuestas
{
    public static IResult De<T>(Resultado<T> resultado) => resultado.Falla switch
    {
        null => Results.Ok(resultado.Valor),
        TipoFalla.NoEncontrado => Results.NotFound(),
        _ => Results.ValidationProblem(resultado.Errores.ToDictionary(), title: "Revisá los datos"),
    };
}
