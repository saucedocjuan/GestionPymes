using System.Drawing;
using System.Globalization;
using System.Text;
using System.Windows.Forms;
using GestionPymes.Application.Servicios;
using GestionPymes.Domain;
using GestionPymes.UI.Impresion;

namespace GestionPymes.UI;

public sealed class ReportesControl : UserControl
{
    private readonly ServiciosApp _app;
    private readonly DateTimePicker _desde = new() { Format = DateTimePickerFormat.Short, Width = 130 };
    private readonly DateTimePicker _hasta = new() { Format = DateTimePickerFormat.Short, Width = 130 };
    private readonly DataGridView _grilla = new() { ReadOnly = true, AutoGenerateColumns = true, AllowUserToAddRows = false, Dock = DockStyle.Fill, BackgroundColor = Color.White, BorderStyle = BorderStyle.None };
    private readonly ComboBox _vista = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 180 };

    public ReportesControl(ServiciosApp app)
    {
        _app = app;
        var titulo = new Label { Text = "Reportes", Dock = DockStyle.Top, Height = 46, Font = new Font("Segoe UI", 16, FontStyle.Bold), ForeColor = Color.FromArgb(30, 64, 110), Padding = new Padding(8, 6, 0, 0) };
        _desde.Value = new DateTime(_app.Reloj.Hoy.Year, _app.Reloj.Hoy.Month, 1);
        _vista.Items.AddRange(new[] { "Resumen del período", "Stock bajo", "Saldos de clientes", "Saldos de proveedores" });
        _vista.SelectedIndex = 0;

        var filas = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 58, Padding = new Padding(10, 4, 10, 2), BackColor = Color.White };
        filas.Controls.AddRange(new Control[]
        {
            Etiqueta("Desde"), _desde, Etiqueta("Hasta"), _hasta, Etiqueta("Vista"), _vista,
            Boton("Generar", Generar), Boton("Exportar CSV", Exportar), Boton("Exportar Excel", ExportarExcel)
        });
        _vista.SelectedIndexChanged += (_, _) => Generar(null, EventArgs.Empty);

        var panel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 6, 10, 10) };
        panel.Controls.Add(_grilla);
        Controls.Add(panel);
        Controls.Add(filas);
        Controls.Add(titulo);
        EstiloGrilla.Aplicar(_grilla);
        Generar(null, EventArgs.Empty);
    }

    private static Label Etiqueta(string texto) => new() { Text = texto, AutoSize = true, Padding = new Padding(2, 10, 4, 0), Font = new Font("Segoe UI", 9) };

    private static Button Boton(string texto, EventHandler accion)
    {
        var b = new Button { Text = texto, Width = 120, Height = 30, Margin = new Padding(8, 6, 0, 0), FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(35, 90, 160), ForeColor = Color.White };
        b.FlatAppearance.BorderSize = 0;
        b.Click += accion;
        return b;
    }

    private void Generar(object? sender, EventArgs e)
    {
        var resultado = _app.Reportes.ExigirAcceso();
        if (!resultado) { MessageBox.Show(resultado.Error, "Acceso denegado", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
        var datos = _app.Reportes.ResumenPeriodo(_desde.Value, _hasta.Value);
        object fuente = _vista.SelectedIndex switch
        {
            1 => _app.Reportes.StockBajo().Select(x => new { x.Codigo, x.Nombre, x.Stock, Minimo = x.Minimo }).ToList(),
            2 => _app.Reportes.Saldos(TipoCuenta.Cliente).Select(x => new { x.Id, x.Nombre, x.Saldo }).ToList(),
            3 => _app.Reportes.Saldos(TipoCuenta.Proveedor).Select(x => new { x.Id, x.Nombre, x.Saldo }).ToList(),
            _ => new[]
            {
                new { Concepto = "Ventas", Valor = datos.Ventas },
                new { Concepto = "Compras", Valor = datos.Compras },
                new { Concepto = "Cobros", Valor = datos.Cobros },
                new { Concepto = "Pagos", Valor = datos.Pagos },
                new { Concepto = "Cantidad de facturas", Valor = (decimal)datos.Facturas },
                new { Concepto = "Cantidad de compras", Valor = (decimal)datos.ComprasCount },
                new { Concepto = "Productos con stock bajo", Valor = (decimal)datos.ProductosStockBajo }
            }.ToList()
        };
        _grilla.DataSource = null;
        _grilla.DataSource = fuente;
    }

    private void Exportar(object? sender, EventArgs e)
    {
        if (_grilla.DataSource is not System.Collections.IEnumerable filas) return;
        using var dlg = new SaveFileDialog { Filter = "CSV|*.csv", FileName = "reporte.csv" };
        if (dlg.ShowDialog() != DialogResult.OK) return;

        var sb = new StringBuilder();
        var columnas = _grilla.Columns.Cast<DataGridViewColumn>().Select(c => c.HeaderText);
        sb.AppendLine(string.Join(",", columnas.Select(Escapar)));
        foreach (DataGridViewRow fila in _grilla.Rows)
        {
            if (fila.IsNewRow) continue;
            sb.AppendLine(string.Join(",", fila.Cells.Cast<DataGridViewCell>()
                .Select(c => Escapar(c.Value?.ToString() ?? string.Empty))));
        }
        File.WriteAllText(dlg.FileName, sb.ToString(), Encoding.UTF8);
        MessageBox.Show("Reporte exportado.", "Exportar", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void ExportarExcel(object? sender, EventArgs e)
    {
        if (_grilla.DataSource is not System.Collections.IEnumerable) return;
        using var dlg = new SaveFileDialog { Filter = "Excel (*.xlsx)|*.xlsx", FileName = "reporte.xlsx" };
        if (dlg.ShowDialog() != DialogResult.OK) return;

        var filas = new List<IReadOnlyList<object?>>();
        filas.Add(_grilla.Columns.Cast<DataGridViewColumn>().Select(c => (object?)c.HeaderText).ToList());
        foreach (DataGridViewRow fila in _grilla.Rows)
        {
            if (fila.IsNewRow) continue;
            filas.Add(fila.Cells.Cast<DataGridViewCell>()
                .Select(c => c.Value is decimal or int or double ? c.Value : (object?)c.Value?.ToString() ?? string.Empty)
                .ToList());
        }
        try
        {
            XlsxSimple.Guardar(dlg.FileName, _vista.SelectedItem?.ToString() ?? "Reporte", filas);
            MessageBox.Show("Reporte exportado a Excel.", "Exportar", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show("No se pudo generar el Excel: " + ex.Message, "Exportar", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private static string Escapar(string valor) =>
        valor.Contains(',') || valor.Contains('"') ? "\"" + valor.Replace("\"", "\"\"") + "\"" : valor;
}
