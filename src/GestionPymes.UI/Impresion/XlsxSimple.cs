using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace GestionPymes.UI.Impresion;

/// <summary>Escribe un .xlsx válido usando solo la BCL (OpenXML empaquetado en ZIP).</summary>
public static class XlsxSimple
{
    public static void Guardar(string archivo, string nombreHoja, IReadOnlyList<IReadOnlyList<object?>> filas)
    {
        using var flujo = new FileStream(archivo, FileMode.Create, FileAccess.Write);
        using var zip = new ZipArchive(flujo, ZipArchiveMode.Create);
        Escribir(zip, "[Content_Types].xml", """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
            <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
            <Default Extension="xml" ContentType="application/xml"/>
            <Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
            <Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
            <Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/>
            </Types>
            """);
        Escribir(zip, "_rels/.rels", """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
            <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/>
            </Relationships>
            """);
        Escribir(zip, "xl/workbook.xml",
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" " +
            "xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">" +
            "<sheets><sheet name=\"" + Xml(AjustarNombre(nombreHoja)) + "\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
        Escribir(zip, "xl/_rels/workbook.xml.rels", """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
            <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/>
            <Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/>
            </Relationships>
            """);
        Escribir(zip, "xl/styles.xml", """
            <?xml version="1.0" encoding="UTF-8" standalone="yes"?>
            <styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
            <fonts count="2"><font><sz val="11"/><name val="Calibri"/></font><font><b/><sz val="11"/><name val="Calibri"/></font></fonts>
            <fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills>
            <borders count="1"><border/></borders>
            <cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>
            <cellXfs count="2"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/><xf numFmtId="0" fontId="1" fillId="0" borderId="0" xfId="0" applyFont="1"/></cellXfs>
            <cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>
            </styleSheet>
            """);

        var hoja = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
        hoja.Append("<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>");
        for (int i = 0; i < filas.Count; i++)
        {
            hoja.Append("<row r=\"").Append(i + 1).Append("\">");
            var fila = filas[i];
            for (int j = 0; j < fila.Count; j++)
            {
                string referencia = Columna(j) + (i + 1);
                object? valor = fila[j];
                string estilo = i == 0 ? " s=\"1\"" : string.Empty;
                if (valor is decimal or double or float or int or long or short or byte)
                {
                    string numero = Convert.ToString(valor, CultureInfo.InvariantCulture) ?? "0";
                    hoja.Append("<c r=\"").Append(referencia).Append('"').Append(estilo)
                        .Append("><v>").Append(numero).Append("</v></c>");
                }
                else
                {
                    hoja.Append("<c r=\"").Append(referencia).Append("\" t=\"inlineStr\"").Append(estilo)
                        .Append("><is><t xml:space=\"preserve\">").Append(Xml(valor?.ToString() ?? string.Empty))
                        .Append("</t></is></c>");
                }
            }
            hoja.Append("</row>");
        }
        hoja.Append("</sheetData></worksheet>");
        Escribir(zip, "xl/worksheets/sheet1.xml", hoja.ToString());
    }

    private static void Escribir(ZipArchive zip, string nombre, string contenido)
    {
        using var entrada = zip.CreateEntry(nombre, CompressionLevel.Optimal).Open();
        using var escritor = new StreamWriter(entrada, new UTF8Encoding(false));
        escritor.Write(contenido);
    }

    private static string Columna(int indice)
    {
        string resultado = string.Empty;
        do
        {
            resultado = (char)('A' + indice % 26) + resultado;
            indice = indice / 26 - 1;
        } while (indice >= 0);
        return resultado;
    }

    private static string AjustarNombre(string nombre)
    {
        var permitidos = new[] { '\\', '/', '?', '*', '[', ']', ':' };
        foreach (char c in permitidos) nombre = nombre.Replace(c, ' ');
        return nombre.Length == 0 ? "Reporte" : nombre.Length <= 31 ? nombre : nombre[..31];
    }

    private static string Xml(string texto) => System.Security.SecurityElement.Escape(texto) ?? string.Empty;
}
