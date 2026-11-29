using System.Drawing;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using GestionPymes.Application.Abstractions;
using GestionPymes.UI.Impresion;

namespace GestionPymes.UI;

public sealed class ContabilidadControl : UserControl
{
    private readonly ServiciosApp _app;
    private readonly DateTimePicker _desde = new() { Format = DateTimePickerFormat.Short, Width = 130 };
    private readonly DateTimePicker _hasta = new() { Format = DateTimePickerFormat.Short, Width = 130 };
    private readonly DataGridView _grilla = new()
    {
        ReadOnly = true, AutoGenerateColumns = true, AllowUserToAddRows = false,
        Dock = DockStyle.Fill, BackgroundColor = Color.White, BorderStyle = BorderStyle.None,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect
    };

    public ContabilidadControl(ServiciosApp app)
    {
        _app = app;
        var titulo = new Label
        {
            Text = "Contabilidad", Dock = DockStyle.Top, Height = 46,
            Font = new Font("Segoe UI", 16, FontStyle.Bold), ForeColor = Color.FromArgb(30, 64, 110),
            Padding = new Padding(8, 6, 0, 0)
        };
        _desde.Value = new DateTime(_app.Reloj.Hoy.Year, 1, 1);
        _hasta.Value = _app.Reloj.Hoy;

        var acciones = new FlowLayoutPanel
        {
            Dock = DockStyle.Top, Height = 54, Padding = new Padding(10, 6, 10, 2), BackColor = Color.White
        };
        acciones.Controls.AddRange(new Control[]
        {
            Etiqueta("Desde"), _desde, Etiqueta("Hasta"), _hasta,
            Boton("Generar asientos", GenerarAsientos),
            Boton("Libro IVA Ventas CSV", (_, _) => ExportarLibro("Libro IVA Ventas", "libro-iva-ventas.csv", true)),
            Boton("Libro IVA Compras CSV", (_, _) => ExportarLibro("Libro IVA Compras", "libro-iva-compras.csv", false)),
            Boton("Libro IVA Ventas XLSX", (_, _) => ExportarLibro("Libro IVA Ventas", "libro-iva-ventas.xlsx", true, true)),
            Boton("Libro IVA Compras XLSX", (_, _) => ExportarLibro("Libro IVA Compras", "libro-iva-compras.xlsx", false, true))
        });

        var panel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 6, 10, 10) };
        panel.Controls.Add(_grilla);
        Controls.Add(panel);
        Controls.Add(acciones);
        Controls.Add(titulo);
        EstiloGrilla.Aplicar(_grilla);
        Refrescar();
    }

    private static Label Etiqueta(string texto) => new()
    {
        Text = texto, AutoSize = true, Padding = new Padding(2, 10, 4, 0), Font = new Font("Segoe UI", 9)
    };

    private static Button Boton(string texto, EventHandler accion)
    {
        var b = new Button
        {
            Text = texto, Width = texto.Length > 18 ? 180 : 130, Height = 30,
            Margin = new Padding(8, 6, 0, 0), FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(35, 90, 160), ForeColor = Color.White
        };
        b.FlatAppearance.BorderSize = 0;
        b.Click += accion;
        return b;
    }

    private void GenerarAsientos(object? sender, EventArgs e)
    {
        var resultado = _app.Contabilidad.GenerarAsientos(_desde.Value.Date, _hasta.Value.Date);
        MessageBox.Show(resultado ? "Asientos generados." : resultado.Error, "Contabilidad",
            MessageBoxButtons.OK, resultado ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        Refrescar();
    }

    private void ExportarLibro(string titulo, string nombreArchivo, bool ventas, bool xlsx = false)
    {
        try
        {
            var filas = ventas
                ? _app.Contabilidad.LibroIvaVentas(_desde.Value.Date, _hasta.Value.Date)
                : _app.Contabilidad.LibroIvaCompras(_desde.Value.Date, _hasta.Value.Date);
            using var dialogo = new SaveFileDialog
            {
                Filter = xlsx ? "Excel (*.xlsx)|*.xlsx" : "CSV (*.csv)|*.csv",
                FileName = nombreArchivo
            };
            if (dialogo.ShowDialog() != DialogResult.OK) return;
            if (xlsx)
            {
                IReadOnlyList<IReadOnlyList<object?>> celdas = filas
                    .Select(f => (IReadOnlyList<object?>)new object?[]
                    {
                        f.Fecha, f.TipoComprobante, f.Numero, f.Documento, f.RazonSocial,
                        f.Neto, f.Iva, f.Total
                    })
                    .ToList();
                XlsxSimple.Guardar(dialogo.FileName, titulo, celdas);
            }
            else
            {
                File.WriteAllText(dialogo.FileName, ConvertirCsv(filas), Encoding.UTF8);
            }
            MessageBox.Show("Libro de IVA exportado.", titulo, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show("No se pudo exportar el libro de IVA: " + ex.Message, titulo,
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void Refrescar()
    {
        _grilla.DataSource = null;
        _grilla.DataSource = _app.Contabilidad.Listar()
            .OrderByDescending(a => a.Fecha)
            .Select(a => new
            {
                a.Numero, a.Fecha, a.Concepto, a.Origen, a.OrigenId, _balanceado = a.Balanceado
            })
            .ToList();
    }

    private static string ConvertirCsv(object? datos)
    {
        if (datos is not System.Collections.IEnumerable enumerable) return string.Empty;
        var filas = enumerable.Cast<object?>().Where(f => f is not null).Take(100_000).ToList();
        if (filas.Count == 0) return string.Empty;

        var propiedades = filas[0]!.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.CanRead && p.GetIndexParameters().Length == 0)
            .OrderBy(p => p.MetadataToken).ToList();
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(",", propiedades.Select(p => Escapar(p.Name))));
        foreach (var fila in filas)
            sb.AppendLine(string.Join(",", propiedades.Select(p => Escapar(Texto(p.GetValue(fila))))));
        return sb.ToString();
    }

    private static string Texto(object? valor) => valor switch
    {
        null => string.Empty,
        DateTime fecha => fecha.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        decimal numero => numero.ToString("0.00", CultureInfo.InvariantCulture),
        IFormattable formateable => formateable.ToString(null, CultureInfo.InvariantCulture) ?? string.Empty,
        _ => valor.ToString() ?? string.Empty
    };

    private static string Escapar(string valor) =>
        valor.Contains(',') || valor.Contains('"') || valor.Contains('\n')
            ? "\"" + valor.Replace("\"", "\"\"") + "\"" : valor;
}
