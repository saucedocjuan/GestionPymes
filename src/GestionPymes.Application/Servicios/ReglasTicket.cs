using System.Globalization;
using GestionPymes.Domain.Entities;

namespace GestionPymes.Application.Servicios;

/// <summary>Contenido del ticket de 80 mm. Lógica pura, reutilizable por impresora y PDF.</summary>
public static class ReglasTicket
{
    public const int Ancho = 32;

    public static List<string> LineasPara(Factura factura, string nombreEmpresa)
    {
        var lineas = new List<string>();
        lineas.Add(Centro((nombreEmpresa ?? string.Empty).ToUpperInvariant()));
        lineas.Add(Centro("COMPROBANTE DE VENTA"));
        lineas.Add(new string('=', Ancho));
        lineas.Add(Cortar($"Factura {factura.Letra} N° {factura.Numero}"));
        lineas.Add(Cortar($"Fecha: {factura.Fecha:dd/MM/yyyy}"));
        lineas.Add(Cortar($"Cliente: {factura.ClienteNombre}"));
        lineas.Add(new string('-', Ancho));
        foreach (var item in factura.Items)
        {
            lineas.Add(Cortar($"{item.Cantidad:N2} x {item.Descripcion}"));
            lineas.Add(Cortar($"  {item.PrecioUnitario:N2} c/u    {item.Subtotal:N2}"));
        }
        lineas.Add(new string('-', Ancho));
        lineas.Add(Derecha("SUBTOTAL", factura.Subtotal));
        lineas.Add(Derecha("IVA", factura.TotalIva));
        lineas.Add(Derecha("TOTAL", factura.Total));
        lineas.Add(new string('=', Ancho));
        lineas.Add(Cortar($"Pago: {factura.FormaPago} / {factura.CondicionPago}"));
        lineas.Add(Centro("¡Gracias por su compra!"));
        return lineas;
    }

    private static string Centro(string texto)
    {
        int espacio = Math.Max(0, Ancho - texto.Length) / 2;
        return new string(' ', espacio) + Cortar(texto);
    }

    private static string Derecha(string etiqueta, decimal valor)
    {
        string numero = valor.ToString("N2", CultureInfo.CurrentCulture);
        string linea = etiqueta + " " + numero;
        return new string(' ', Math.Max(0, Ancho - linea.Length)) + Cortar(linea);
    }

    private static string Cortar(string texto)
    {
        string plano = (texto ?? string.Empty).Replace('\r', ' ').Replace('\n', ' ');
        return plano.Length <= Ancho ? plano : plano[..Ancho];
    }
}
