using System.Drawing;
using System.Drawing.Printing;
using GestionPymes.Application.Servicios;

namespace GestionPymes.UI.Impresion;

/// <summary>Recibo de cobro/pago en papel de 80 mm.</summary>
public sealed class ImpresorRecibo : PrintDocument
{
    private readonly ReciboDatos _recibo;
    private readonly Font _fuente = new("Consolas", 8);
    private readonly Brush _pincel = new SolidBrush(Color.Black);
    private int _linea;

    public IReadOnlyList<string> Lineas => _recibo.Lineas;

    public ImpresorRecibo(ReciboDatos recibo)
    {
        _recibo = recibo;
        DocumentName = "Recibo " + recibo.Comprobante;
        DefaultPageSettings.PaperSize = new PaperSize("Recibo 80mm", 315, 1200);
        DefaultPageSettings.Margins = new Margins(8, 8, 8, 8);
    }

    protected override void OnPrintPage(PrintPageEventArgs e)
    {
        base.OnPrintPage(e);
        var g = e.Graphics;
        if (g == null) return;
        var area = e.MarginBounds;
        float altoLinea = _fuente.GetHeight(g) + 2;
        while (_linea < _recibo.Lineas.Count)
        {
            float y = area.Top + (_linea % 40) * altoLinea;
            if (y + altoLinea > area.Bottom) break;
            g.DrawString(_recibo.Lineas[_linea++], _fuente, _pincel, area.Left, y);
        }
        e.HasMorePages = _linea < _recibo.Lineas.Count;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _fuente.Dispose();
            _pincel.Dispose();
        }
        base.Dispose(disposing);
    }

    public static void GuardarPdf(ReciboDatos recibo, string archivo) =>
        PdfSimple.GuardarTicket(archivo, "Recibo " + recibo.Comprobante, recibo.Lineas);

    public static void Imprimir(ReciboDatos recibo)
    {
        using var documento = new ImpresorRecibo(recibo);
        documento.Print();
    }
}
