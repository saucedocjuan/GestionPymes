using System.Drawing;
using System.Windows.Forms;
using GestionPymes.Application.Servicios;

namespace GestionPymes.UI;

public sealed class DashboardControl : UserControl
{
    private readonly ServiciosApp _app;
    private readonly Label _ventas = new() { Font = new Font("Segoe UI", 20, FontStyle.Bold) };
    private readonly Label _compras = new() { Font = new Font("Segoe UI", 20, FontStyle.Bold) };
    private readonly Label _cobros = new() { Font = new Font("Segoe UI", 20, FontStyle.Bold) };
    private readonly Label _alertas = new() { Font = new Font("Segoe UI", 20, FontStyle.Bold) };
    private readonly DataGridView _grilla = new() { ReadOnly = true, AutoGenerateColumns = true, AllowUserToAddRows = false, Dock = DockStyle.Fill, BackgroundColor = Color.White, BorderStyle = BorderStyle.None };

    public DashboardControl(ServiciosApp app)
    {
        _app = app;
        var titulo = new Label { Text = "Inicio", Dock = DockStyle.Top, Height = 46, Font = new Font("Segoe UI", 16, FontStyle.Bold), ForeColor = Color.FromArgb(30, 64, 110), Padding = new Padding(8, 6, 0, 0) };
        var tarjetas = new TableLayoutPanel { Dock = DockStyle.Top, Height = 110, ColumnCount = 4, RowCount = 2, Padding = new Padding(8) };
        for (int i = 0; i < 4; i++) tarjetas.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        tarjetas.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        tarjetas.RowStyles.Add(new RowStyle(SizeType.Absolute, 70));
        AgregarTarjeta(tarjetas, "Ventas del mes", _ventas, 0);
        AgregarTarjeta(tarjetas, "Compras del mes", _compras, 1);
        AgregarTarjeta(tarjetas, "Cobros del mes", _cobros, 2);
        AgregarTarjeta(tarjetas, "Productos con stock bajo", _alertas, 3);

        var lista = new Label { Text = "Últimas facturas", Dock = DockStyle.Top, Height = 30, Font = new Font("Segoe UI", 11, FontStyle.Bold), Padding = new Padding(8, 4, 0, 0) };
        var panel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(8, 0, 8, 8) };
        panel.Controls.Add(_grilla);
        Controls.Add(panel);
        Controls.Add(lista);
        Controls.Add(tarjetas);
        Controls.Add(titulo);
        EstiloGrilla.Aplicar(_grilla);
        Actualizar();
    }

    private static void AgregarTarjeta(TableLayoutPanel tabla, string texto, Label valor, int columna)
    {
        valor.ForeColor = Color.FromArgb(35, 90, 160);
        valor.TextAlign = ContentAlignment.MiddleCenter;
        valor.Dock = DockStyle.Fill;
        tabla.Controls.Add(new Label { Text = texto, TextAlign = ContentAlignment.MiddleCenter, Dock = DockStyle.Fill, Font = new Font("Segoe UI", 9), ForeColor = Color.FromArgb(100, 110, 125) }, columna, 0);
        tabla.Controls.Add(valor, columna, 1);
    }

    private void Actualizar()
    {
        _app.Reportes.ExigirAcceso();
        var hoy = _app.Reloj.Hoy;
        var resumen = _app.Reportes.ResumenPeriodo(new DateTime(hoy.Year, hoy.Month, 1), hoy);
        _ventas.Text = resumen.Ventas.ToString("C0");
        _compras.Text = resumen.Compras.ToString("C0");
        _cobros.Text = resumen.Cobros.ToString("C0");
        _alertas.Text = resumen.ProductosStockBajo.ToString();
        _grilla.DataSource = null;
        _grilla.DataSource = _app.Facturas.Listar().Take(15).Select(f => new
        {
            f.Numero, f.Fecha, Cliente = f.ClienteNombre, f.Total, Estado = f.Estado.ToString()
        }).ToList();
    }
}
