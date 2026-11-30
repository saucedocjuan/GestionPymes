using System.Drawing;
using System.Drawing.Printing;
using GestionPymes.Application.Servicios;
using GestionPymes.Domain.Entities;

namespace GestionPymes.UI.Impresion;

/// <summary>Ticket de mostrador en papel de 80 mm, independiente del comprobante A4.</summary>
public sealed class ImpresorTicket : PrintDocument
{
    private readonly Factura _factura;
    private readonly Font _fuente = new("Consolas", 8);
    private readonly Brush _pincel = new SolidBrush(Color.Black);
    private readonly IReadOnlyList<string> _lineas;
    private int _linea;

    public IReadOnlyList<string> Lineas => _lineas;

    public ImpresorTicket(Factura factura, EmpresaConfig? config = null)
    {
        _factura = factura;
        _lineas = LineasPara(factura, config);
        DocumentName = "Ticket " + factura.Numero;
        DefaultPageSettings.PaperSize = new PaperSize("Ticket 80mm", 315, 1200);
        DefaultPageSettings.Margins = new Margins(8, 8, 8, 8);
    }

    public static List<string> LineasPara(Factura factura, EmpresaConfig? config = null) =>
        ReglasTicket.LineasPara(factura, (config ?? new EmpresaConfig()).Nombre);

    protected override void OnPrintPage(PrintPageEventArgs e)
    {
        base.OnPrintPage(e);
        var g = e.Graphics;
        if (g == null) return;
        var area = e.MarginBounds;
        float altoLinea = _fuente.GetHeight(g) + 2;
        while (_linea < _lineas.Count)
        {
            float y = area.Top + (_linea % 40) * altoLinea;
            if (y + altoLinea > area.Bottom) break;
            g.DrawString(_lineas[_linea++], _fuente, _pincel, area.Left, y);
        }
        e.HasMorePages = _linea < _lineas.Count;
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

    public static void GuardarPdf(Factura factura, string archivo, EmpresaConfig? config = null) =>
        PdfSimple.GuardarTicket(archivo, "Ticket " + factura.Numero, LineasPara(factura, config));

    public static void Imprimir(Factura factura, EmpresaConfig? config = null)
    {
        using var documento = new ImpresorTicket(factura, config);
        documento.Print();
    }

    public static void VistaPrevia(Factura factura, EmpresaConfig? config = null)
    {
        using var documento = new ImpresorTicket(factura, config);
        using var dialogo = new PrintPreviewDialog { Document = documento, WindowState = FormWindowState.Maximized };
        dialogo.ShowDialog();
    }

}
