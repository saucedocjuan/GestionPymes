using System.Globalization;
using System.Text;

namespace GestionPymes.UI.Impresion;

/// <summary>Generador PDF mínimo y paginado (PDF 1.4, fuente Courier). Sin librerías de terceros.</summary>
public static class PdfSimple
{
    private const int LineasPorPagina = 56;
    private const int Ancho = 595;
    private const int Alto = 842;

    public static void Guardar(string archivo, string titulo, IEnumerable<string> lineas,
        bool[][]? qr = null) =>
        Escribir(archivo, titulo, lineas, qr, Ancho, Alto, LineasPorPagina, 95, 9, 11, 40, 800);

    /// <summary>Ticket de 80 mm: página estrecha y líneas cortas, sin QR.</summary>
    public static void GuardarTicket(string archivo, string titulo, IEnumerable<string> lineas) =>
        Escribir(archivo, titulo, lineas, null, 250, 560, 30, 32, 8, 10, 10, 540);

    private static void Escribir(string archivo, string titulo, IEnumerable<string> lineas,
        bool[][]? qr, int ancho, int alto, int lineasPorPagina, int maximoCaracteres,
        int tamanoFuente, int interlineado, int margenIzquierdo, int primeraLinea)
    {
        var todas = lineas.Select(linea => Cortar(linea, maximoCaracteres)).ToList();
        if (todas.Count == 0) todas.Add(string.Empty);
        int paginas = (todas.Count + lineasPorPagina - 1) / lineasPorPagina;

        using var flujo = new FileStream(archivo, FileMode.Create, FileAccess.Write);
        using var salida = new BinaryWriter(flujo, Encoding.Latin1);
        var objetos = new List<byte[]>();

        var kids = string.Join(' ', Enumerable.Range(0, paginas).Select(i => (4 + i) + " 0 R"));
        objetos.Add(Bytes("<< /Type /Catalog /Pages 2 0 R >>"));
        objetos.Add(Bytes("<< /Type /Pages /Kids [" + kids + "] /Count " + paginas + " >>"));
        objetos.Add(Bytes("<< /Type /Font /Subtype /Type1 /BaseFont /Courier /Encoding /WinAnsiEncoding >>"));

        for (int i = 0; i < paginas; i++)
        {
            int idPagina = 4 + i;
            int idContenido = 4 + paginas + i;
            objetos.Add(Bytes("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 " + ancho + " " + alto +
                "] /Resources << /Font << /F1 3 0 R >> >> /Contents " + idContenido + " 0 R >>"));
        }

        for (int i = 0; i < paginas; i++)
        {
            var porPagina = todas.Skip(i * lineasPorPagina).Take(lineasPorPagina).ToList();
            porPagina.Add(Cortar("Página " + (i + 1) + " / " + paginas + " — " + titulo, maximoCaracteres));
            var contenido = new StringBuilder("BT /F1 " + tamanoFuente + " Tf " + interlineado +
                " TL " + margenIzquierdo + " " + primeraLinea + " Td\n");
            foreach (string linea in porPagina)
                contenido.Append('(').Append(Escapar(linea)).Append(") Tj T*\n");
            contenido.Append("ET\n");
            if (i == 0 && qr != null) contenido.Append(DibujarQr(qr));
            byte[] bytes = Bytes(contenido.ToString());
            objetos.Add(Bytes("<< /Length " + bytes.Length + " >>\nstream\n").Concat(bytes)
                .Concat(Bytes("endstream")).ToArray());
        }

        salida.Write(Bytes("%PDF-1.4\n"));
        var desplazamientos = new List<int>();
        for (int i = 0; i < objetos.Count; i++)
        {
            desplazamientos.Add((int)flujo.Position);
            salida.Write(Bytes((i + 1) + " 0 obj\n"));
            salida.Write(objetos[i]);
            salida.Write(Bytes("\nendobj\n"));
        }

        long inicioXref = flujo.Position;
        var xref = new StringBuilder("xref\n0 " + (objetos.Count + 1) + "\n0000000000 65535 f \n");
        foreach (int desplazamiento in desplazamientos)
            xref.Append(desplazamiento.ToString("D10")).Append(" 00000 n \n");
        xref.Append("trailer\n<< /Size ").Append(objetos.Count + 1).Append(" /Root 1 0 R >>\n")
            .Append("startxref\n").Append(inicioXref).Append("\n%%EOF\n");
        salida.Write(Bytes(xref.ToString()));
        salida.Flush();
    }

    /// <summary>Dibuja el QR como rectángulos PDF: no requiere imágenes ni streams binarios.</summary>
    private static string DibujarQr(bool[][] matriz)
    {
        int n = matriz.Length;
        if (n == 0) return string.Empty;
        float modulo = 90f / (n + 4f);
        float x = 470f + 2f * modulo;
        float y = 50f + 2f * modulo;
        var resultado = new StringBuilder("q 0 0 0 rg\n");
        for (int fila = 0; fila < n; fila++)
            for (int columna = 0; columna < matriz[fila].Length; columna++)
                if (matriz[fila][columna])
                    resultado.Append((x + columna * modulo).ToString("0.00", CultureInfo.InvariantCulture))
                        .Append(' ')
                        .Append((y + (n - 1 - fila) * modulo).ToString("0.00", CultureInfo.InvariantCulture))
                        .Append(' ')
                        .Append(modulo.ToString("0.00", CultureInfo.InvariantCulture))
                        .Append(' ')
                        .Append(modulo.ToString("0.00", CultureInfo.InvariantCulture))
                        .Append(" re f\n");
        return resultado.Append("Q\n").ToString();
    }

    private static byte[] Bytes(string texto) => Encoding.Latin1.GetBytes(texto);

    private static string Escapar(string texto)
    {
        var resultado = new StringBuilder();
        foreach (char c in texto)
        {
            if (c is '(' or ')' or '\\') resultado.Append('\\').Append(c);
            else if (c is '\r' or '\n') resultado.Append(' ');
            else resultado.Append(c <= 255 ? c : '?');
        }
        return resultado.ToString();
    }

    private static string Cortar(string texto, int maximo) =>
        texto.Length <= maximo ? texto : texto[..maximo];
}
