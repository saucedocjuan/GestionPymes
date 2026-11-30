using QRCoder;

namespace GestionPymes.UI.Impresion;

/// <summary>Convierte la URL del QR de AFIP en una matriz de módulos para imprimir.</summary>
public static class QrComprobante
{
    public static bool[][]? Matriz(string? contenido)
    {
        if (string.IsNullOrWhiteSpace(contenido)) return null;
        using var generador = new QRCodeGenerator();
        using var datos = generador.CreateQrCode(contenido, QRCodeGenerator.ECCLevel.Q);
        var filas = datos.ModuleMatrix;
        var matriz = new bool[filas.Count][];
        for (int fila = 0; fila < filas.Count; fila++)
        {
            var modulo = new bool[filas[fila].Count];
            for (int columna = 0; columna < modulo.Length; columna++)
                modulo[columna] = filas[fila][columna];
            matriz[fila] = modulo;
        }
        return matriz;
    }
}
