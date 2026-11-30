using System.Globalization;

namespace GestionPymes.Application.Servicios;

/// <summary>Líneas puras del recibo de cobro/pago, con el ancho del papel de 80 mm.</summary>
public static class ReglasRecibo
{
    public const int Ancho = 32;

    public static IReadOnlyList<string> LineasPara(string empresa, string tipo, string comprobante,
        DateTime fecha, string entidad, string concepto, decimal importe, string formaPago, decimal saldo)
    {
        var lineas = new List<string>
        {
            Corte(empresa),
            new string('-', Ancho),
            Corte(tipo + " " + comprobante),
            "Fecha: " + fecha.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
            Corte(entidad),
            Corte(concepto),
            new string('-', Ancho),
            "IMPORTE: " + importe.ToString("C2", CultureInfo.CurrentCulture),
            "Forma de pago: " + Corte(formaPago, 17),
            "Saldo luego del movimiento: " + saldo.ToString("C2", CultureInfo.CurrentCulture),
            new string('-', Ancho),
            "Recibo generado por GestionPymes"
        };
        // Todas las líneas respetan el ancho del papel, incluso los textos libres.
        return lineas.Select(linea => Corte(linea)).ToList();
    }

    private static string Corte(string texto) => Corte(texto, Ancho);

    private static string Corte(string texto, int maximo)
    {
        string limpio = (texto ?? string.Empty).Replace('\r', ' ').Replace('\n', ' ');
        return limpio.Length <= maximo ? limpio : limpio[..maximo];
    }
}
