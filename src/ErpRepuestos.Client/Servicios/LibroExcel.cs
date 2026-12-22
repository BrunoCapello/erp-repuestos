using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;

namespace ErpRepuestos.Client.Servicios;

/// <summary>Arma un .xlsx de una hoja: títulos en negrita, números como números y el resto como texto.</summary>
public static class LibroExcel
{
    private const string Principal = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Paquete = "http://schemas.openxmlformats.org/package/2006";
    private const string Oficina = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Tipos = "application/vnd.openxmlformats-officedocument.spreadsheetml";

    public static byte[] Armar(TablaExportable tabla)
    {
        using var memoria = new MemoryStream();
        using (var zip = new ZipArchive(memoria, ZipArchiveMode.Create, leaveOpen: true))
        {
            Parte(zip, "[Content_Types].xml", $"""
                <Types xmlns="{Paquete}/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="{Tipos}.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="{Tipos}.worksheet+xml"/><Override PartName="/xl/styles.xml" ContentType="{Tipos}.styles+xml"/></Types>
                """);
            Parte(zip, "_rels/.rels", $"""
                <Relationships xmlns="{Paquete}/relationships"><Relationship Id="rId1" Type="{Oficina}/officeDocument" Target="xl/workbook.xml"/></Relationships>
                """);
            Parte(zip, "xl/workbook.xml", $"""
                <workbook xmlns="{Principal}" xmlns:r="{Oficina}"><sheets><sheet name="Detalle" sheetId="1" r:id="rId1"/></sheets></workbook>
                """);
            Parte(zip, "xl/_rels/workbook.xml.rels", $"""
                <Relationships xmlns="{Paquete}/relationships"><Relationship Id="rId1" Type="{Oficina}/worksheet" Target="worksheets/sheet1.xml"/><Relationship Id="rId2" Type="{Oficina}/styles" Target="styles.xml"/></Relationships>
                """);

            // Estilos: 0 normal, 1 título en negrita, 2 número con separador de miles.
            Parte(zip, "xl/styles.xml", $"""
                <styleSheet xmlns="{Principal}"><fonts count="2"><font><sz val="11"/><name val="Calibri"/></font><font><b/><sz val="11"/><name val="Calibri"/></font></fonts><fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills><borders count="1"><border/></borders><cellStyleXfs count="1"><xf/></cellStyleXfs><cellXfs count="3"><xf xfId="0"/><xf xfId="0" fontId="1" applyFont="1"/><xf xfId="0" numFmtId="4" applyNumberFormat="1"/></cellXfs><cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>
                """);
            Parte(zip, "xl/worksheets/sheet1.xml", Hoja(tabla));
        }

        return memoria.ToArray();
    }

    private static string Hoja(TablaExportable tabla)
    {
        var texto = new StringBuilder();
        using (var xml = XmlWriter.Create(texto, new XmlWriterSettings { OmitXmlDeclaration = true, CheckCharacters = false }))
        {
            xml.WriteStartElement("worksheet", Principal);
            xml.WriteStartElement("cols", Principal);
            for (var c = 0; c < tabla.Titulos.Count; c++)
            {
                var largo = tabla.Filas.Select(f => f[c]?.ToString()?.Length ?? 0).Append(tabla.Titulos[c].Length).Max();
                xml.WriteStartElement("col", Principal);
                xml.WriteAttributeString("min", (c + 1).ToString(CultureInfo.InvariantCulture));
                xml.WriteAttributeString("max", (c + 1).ToString(CultureInfo.InvariantCulture));
                xml.WriteAttributeString("width", Math.Clamp(largo + 3, 8, 60).ToString(CultureInfo.InvariantCulture));
                xml.WriteAttributeString("customWidth", "1");
                xml.WriteEndElement();
            }

            xml.WriteEndElement();
            xml.WriteStartElement("sheetData", Principal);

            // Una columna de importes va toda con dos decimales; una de cantidades enteras, sin decimales.
            var conDecimales = tabla.Titulos.Select((titulo, n) => titulo.Contains("unitario", StringComparison.OrdinalIgnoreCase)
                || titulo.Contains("total", StringComparison.OrdinalIgnoreCase)
                || tabla.Filas.Any(f => f[n] is decimal d && d != decimal.Truncate(d))).ToArray();
            Fila(xml, tabla.Titulos, 1, conDecimales);
            foreach (var fila in tabla.Filas)
            {
                Fila(xml, fila, 0, conDecimales);
            }

            xml.WriteEndElement();
            xml.WriteEndElement();
        }

        return texto.ToString();
    }

    private static void Fila(XmlWriter xml, IReadOnlyList<object?> celdas, int estilo, bool[] conDecimales)
    {
        xml.WriteStartElement("row", Principal);
        for (var n = 0; n < celdas.Count; n++)
        {
            var valor = celdas[n];
            xml.WriteStartElement("c", Principal);
            if (valor is decimal numero)
            {
                xml.WriteAttributeString("s", conDecimales[n] ? "2" : "0");
                xml.WriteElementString("v", Principal, numero.ToString(CultureInfo.InvariantCulture));
            }
            else
            {
                xml.WriteAttributeString("s", estilo.ToString(CultureInfo.InvariantCulture));
                xml.WriteAttributeString("t", "inlineStr");
                xml.WriteStartElement("is", Principal);
                xml.WriteElementString("t", Principal, new string((valor?.ToString() ?? "").Where(XmlConvert.IsXmlChar).ToArray()));
                xml.WriteEndElement();
            }

            xml.WriteEndElement();
        }

        xml.WriteEndElement();
    }

    private static void Parte(ZipArchive zip, string nombre, string contenido)
    {
        using var escritor = new StreamWriter(zip.CreateEntry(nombre).Open(), new UTF8Encoding(false));
        escritor.Write("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n");
        escritor.Write(contenido.Trim());
    }
}
