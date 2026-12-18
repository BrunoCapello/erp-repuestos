namespace ErpRepuestos.Infrastructure.Seguridad;

/// <summary>
/// Reglas para las claves de los usuarios. Se configuran en appsettings (sección "Erp:Claves").
/// Por defecto alcanza con un PIN de 4 caracteres, para entrar rápido en el mostrador;
/// el bloqueo por intentos fallidos sigue activo igual.
/// </summary>
public sealed class PoliticaClaves
{
    public const string Seccion = "Erp:Claves";

    public int LargoMinimo { get; set; } = 4;

    public bool RequiereNumero { get; set; }

    public bool RequiereMayuscula { get; set; }

    public bool RequiereMinuscula { get; set; }

    public bool RequiereSimbolo { get; set; }

    public int IntentosAntesDeBloquear { get; set; } = 5;

    public int MinutosDeBloqueo { get; set; } = 15;

    /// <summary>Texto para mostrar en la pantalla de cambio de clave.</summary>
    public string Descripcion()
    {
        var requisitos = new List<string>();
        if (RequiereMayuscula)
        {
            requisitos.Add("una mayúscula");
        }

        if (RequiereMinuscula)
        {
            requisitos.Add("una minúscula");
        }

        if (RequiereNumero)
        {
            requisitos.Add("un número");
        }

        if (RequiereSimbolo)
        {
            requisitos.Add("un símbolo");
        }

        var texto = $"Mínimo {LargoMinimo} caracteres";
        return requisitos.Count == 0
            ? texto + "."
            : $"{texto}, con al menos {string.Join(", ", requisitos[..^1])}{(requisitos.Count > 1 ? " y " : "")}{requisitos[^1]}.";
    }
}
