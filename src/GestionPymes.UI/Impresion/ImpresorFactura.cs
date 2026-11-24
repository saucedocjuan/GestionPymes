using System.Drawing;
using System.Drawing.Printing;
using GestionPymes.Domain.Entities;

namespace GestionPymes.UI.Impresion;

/// <summary>Impresión real y paginada del comprobante, sin depender de PDF.</summary>
public sealed class ImpresorFactura : PrintDocument
{
    private readonly Factura _factura;
    private readonly EmpresaConfig _config;
    private readonly Font _fuente = new("Consolas", 9);
    private readonly Font _negrita = new("Consolas", 11, FontStyle.Bold);
    private readonly Brush _pincel = new SolidBrush(Color.Black);
    private int _linea;
    private readonly List<string> _lineas = new();

    public IReadOnlyList<string> Lineas => _lineas;

    public ImpresorFactura(Factura factura, EmpresaConfig? config = null)
    {
        _factura = factura;
        _config = config ?? new EmpresaConfig();
        DocumentName = "Factura " + factura.Numero;
        DefaultPageSettings.PaperSize = new PaperSize("A4", 827, 1169);
        DefaultPageSettings.Margins = new Margins(40, 40, 40, 40);
        _lineas.Add(_config.Nombre.ToUpperInvariant());
        _lineas.Add(new string('=', 60));
        _lineas.Add($"Factura N°: {factura.Numero}    Fecha: {factura.Fecha:dd/MM/yyyy}");
        _lineas.Add($"Cliente: {factura.ClienteNombre}    Condición: {factura.Estado}");
        _lineas.Add(new string('-', 60));
        _lineas.Add($"{"Código",-14} {"Descripción",-22} {"Cant.",7} {"Precio",10} {"Subtotal",11}");
        _lineas.Add(new string('-', 60));
        foreach (var item in factura.Items)
            _lineas.Add($"{item.Codigo,-14} {item.Descripcion,-22} {item.Cantidad,7:N2} {item.PrecioUnitario,10:N2} {item.Subtotal,11:N2}");
        _lineas.Add(new string('-', 60));
        _lineas.Add($"{"Subtotal:",48} {factura.Subtotal,11:N2}");
        _lineas.Add($"{"Descuento:",48} {factura.Descuento,11:N2}");
        _lineas.Add($"{"IVA:",48} {factura.TotalIva,11:N2}");
        _lineas.Add($"{"TOTAL:",48} {factura.Total,11:N2}");
        _lineas.Add($"Forma de pago: {factura.FormaPago}");
        if (!string.IsNullOrWhiteSpace(factura.Observaciones))
        {
            _lineas.Add("Observaciones:");
            _lineas.Add(factura.Observaciones);
        }
    }

    protected override void OnPrintPage(PrintPageEventArgs e)
    {
        base.OnPrintPage(e);
        var g = e.Graphics;
        if (g == null) return;

        var area = e.MarginBounds;
        float altoLinea = _fuente.GetHeight(g) + 3;
        int maximo = Math.Max(1, (int)((area.Height - 60) / altoLinea));
        float y = area.Top;

        while (_linea < _lineas.Count && y + altoLinea <= area.Bottom - 40)
        {
            string texto = _lineas[_linea++];
            if (_linea <= 4) g.DrawString(texto, _negrita, _pincel, area.Left, y);
            else g.DrawString(Cortar(texto, 96), _fuente, _pincel, area.Left, y);
            y += altoLinea;
        }

        g.DrawString($"Página {_linea} / {_lineas.Count} — {_factura.Numero}", _fuente, _pincel,
            area.Left, area.Bottom - 28);
        e.HasMorePages = _linea < _lineas.Count;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _fuente.Dispose();
            _negrita.Dispose();
            _pincel.Dispose();
        }
        base.Dispose(disposing);
    }

    private static string Cortar(string texto, int maximo) =>
        texto.Length <= maximo ? texto : texto[..maximo];

    public static void VistaPrevia(Factura factura, EmpresaConfig? config = null)
    {
        using var documento = new ImpresorFactura(factura, config);
        using var dialogo = new PrintPreviewDialog { Document = documento, WindowState = FormWindowState.Maximized };
        dialogo.ShowDialog();
    }

    public static void Imprimir(Factura factura, EmpresaConfig? config = null)
    {
        using var documento = new ImpresorFactura(factura, config);
        documento.Print();
    }
}
