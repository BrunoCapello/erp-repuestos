using ErpRepuestos.Client.Comportamientos;

namespace ErpRepuestos.Tests;

/// <summary>Buscar escribiendo en un combo.</summary>
public sealed class BuscablePruebas
{
    private static readonly string[] Bancos = ["Nación", "Provincia de Buenos Aires", "Ciudad", "Bancor (Córdoba)", "Banco Galicia"];

    [Theory]
    [InlineData("c", "Ciudad")] // una letra: el primero que empieza con ella
    [InlineData("N", "Nación")]
    [InlineData("cordoba", "Bancor (Córdoba)")] // sin acentos, en cualquier parte
    [InlineData("aires prov", "Provincia de Buenos Aires")] // palabras en cualquier orden
    public void Encuentra_lo_que_se_escribe(string buscado, string esperado) => Assert.Equal(esperado, Bancos[Buscable.Mejor(buscado, Bancos)]);

    [Fact]
    public void Sin_coincidencias_no_elige_nada()
    {
        Assert.Equal(-1, Buscable.Mejor("zz", Bancos));
        Assert.False(Buscable.Coincide("g", "Banco Galicia"));
        Assert.True(Buscable.Coincide("gal", "Banco Galicia"));
    }
}
