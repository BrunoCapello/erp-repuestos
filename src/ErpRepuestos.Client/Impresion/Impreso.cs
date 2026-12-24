using ErpRepuestos.Contratos.Configuracion;

namespace ErpRepuestos.Client.Impresion;

/// <summary>Un dato con su título ("Vendedor:" + "Mostrador 1").</summary>
public sealed record DatoImpreso(string Titulo, string Valor);

/// <param name="Peso">Parte del ancho que ocupa, en relación con las otras.</param>
/// <param name="Derecha">Los números van alineados a la derecha.</param>
public sealed record ColumnaImpresa(string Titulo, float Peso, bool Derecha = false);

public sealed record TablaImpresa(string Titulo, IReadOnlyList<ColumnaImpresa> Columnas, IReadOnlyList<string[]> Filas);

/// <param name="Fuerte">El total, que va más grande.</param>
public sealed record TotalImpreso(string Titulo, string Valor, bool Fuerte = false);

/// <summary>La autorización de ARCA: el QR y al lado los renglones.</summary>
/// <param name="CodigoTipo">El código de ARCA que va bajo la letra ("01" es factura A).</param>
public sealed record AutorizacionImpresa(string CodigoTipo, string Qr, IReadOnlyList<string> Renglones);

/// <summary>
/// Un comprobante listo para dibujar: solo textos, sin saber si termina en papel, en PDF o en pantalla. Lo arma
/// <see cref="ArmadorImpresos"/> y lo dibuja <see cref="DibujanteImpreso"/>.
/// </summary>
/// <param name="Letra">A, B, X... Va en el recuadro del medio. null: sin recuadro.</param>
/// <param name="Leyenda">Aviso bajo el título (ej. "Documento no válido como factura").</param>
/// <param name="Datos">Arriba a la derecha: número, fecha, vendedor...</param>
/// <param name="Firma">Renglón para firmar al pie (ej. "Recibí conforme"). null: sin firma.</param>
public sealed record Impreso(
    EmpresaDto Empresa,
    string Titulo,
    string Numero,
    string? Letra,
    string? Leyenda,
    IReadOnlyList<DatoImpreso> Datos,
    string TituloTitular,
    IReadOnlyList<DatoImpreso> TitularIzquierda,
    IReadOnlyList<DatoImpreso> TitularDerecha,
    IReadOnlyList<TablaImpresa> Tablas,
    IReadOnlyList<TotalImpreso> Totales,
    IReadOnlyList<string> Notas,
    string? Firma = null,
    bool Anulado = false,
    AutorizacionImpresa? Autorizacion = null) : IDocumentoImprimible
{
    public string Nombre => $"{Titulo} {Numero}";

    /// <summary>Nombre sugerido para el archivo.</summary>
    public string NombreArchivo => string.Concat(Nombre.Select(c => char.IsLetterOrDigit(c) || c is ' ' or '-' ? c : '-'));

    public byte[] Pdf() => DibujanteImpreso.Pdf(this);

    public int CantidadHojas => DibujanteImpreso.CantidadPaginas(this);

    public IReadOnlyList<byte[]> Imagenes(int ppp, int maximo = int.MaxValue) => DibujanteImpreso.Imagenes(this, ppp, maximo);
}
