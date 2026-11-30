using System.Drawing;
using System.Globalization;
using System.Text;
using System.Windows.Forms;
using GestionPymes.Application.Servicios;
using GestionPymes.Domain;
using GestionPymes.UI.Impresion;

namespace GestionPymes.UI;

/// <summary>Exportación general de los módulos que el rol puede consultar, en CSV, XLSX o PDF.</summary>
public sealed class ExportacionControl : UserControl
{
    private readonly ServiciosApp _app;
    private readonly ComboBox _modulo = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
    private readonly DataGridView _grilla = new()
    {
        ReadOnly = true, AutoGenerateColumns = true, AllowUserToAddRows = false,
        Dock = DockStyle.Fill, BackgroundColor = Color.White, BorderStyle = BorderStyle.None
    };
    private readonly Label _aviso = new() { Dock = DockStyle.Bottom, Height = 30, ForeColor = Color.FromArgb(110, 120, 135) };
    private ExportacionService.Tabla _tabla = new();

    public ExportacionControl(ServiciosApp app)
    {
        _app = app;
        var titulo = new Label
        {
            Text = "Exportación general", Dock = DockStyle.Top, Height = 46,
            Font = new Font("Segoe UI", 16, FontStyle.Bold),
            ForeColor = Color.FromArgb(30, 64, 110), Padding = new Padding(8, 6, 0, 0)
        };

        var filtros = new FlowLayoutPanel
        {
            Dock = DockStyle.Top, Height = 56, Padding = new Padding(10, 4, 10, 2), BackColor = Color.White
        };
        var modulos = _app.Exportacion.ModulosDisponibles();
        _modulo.DataSource = modulos;
        filtros.Controls.AddRange(new Control[]
        {
            new Label { Text = "Módulo", AutoSize = true, Padding = new Padding(2, 10, 4, 0), Font = new Font("Segoe UI", 9) },
            _modulo,
            Boton("CSV", ExportarCsv),
            Boton("Excel", ExportarXlsx),
            Boton("PDF", ExportarPdf)
        });

        var panel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 6, 10, 10) };
        panel.Controls.Add(_grilla);
        Controls.Add(_aviso);
        Controls.Add(panel);
        Controls.Add(filtros);
        Controls.Add(titulo);
        EstiloGrilla.Aplicar(_grilla);
        _modulo.SelectedIndexChanged += (_, _) => Mostrar();
        Mostrar();
    }

    private static Button Boton(string texto, EventHandler accion)
    {
        var b = new Button
        {
            Text = texto, Width = 90, Height = 30, Margin = new Padding(8, 6, 0, 0),
            FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(35, 90, 160), ForeColor = Color.White
        };
        b.FlatAppearance.BorderSize = 0;
        b.Click += accion;
        return b;
    }

    private Modulo ModuloSeleccionado => _modulo.SelectedItem is Modulo m ? m : Modulo.Reportes;

    private void Mostrar()
    {
        _tabla = _app.Exportacion.Obtener(ModuloSeleccionado);
        var filas = _tabla.Filas.Select(f =>
        {
            var diccionario = new Dictionary<string, object?>();
            for (int i = 0; i < _tabla.Columnas.Count && i < f.Count; i++)
            {
                object? valor = f[i];
                diccionario[_tabla.Columnas[i]] = valor is DateTime fecha
                    ? fecha.ToString("dd/MM/yyyy")
                    : valor is bool booleano
                        ? (booleano ? "Sí" : "No")
                        : valor is decimal numero
                            ? numero.ToString("N2", CultureInfo.CurrentCulture)
                            : valor;
            }
            return diccionario;
        }).ToList();
        _grilla.DataSource = null;
        _grilla.DataSource = filas;
        _aviso.Text = $"{_tabla.Nombre}: {filas.Count} fila(s). Los permisos se aplican antes de exportar.";
    }

    private string? Elegir(string filtro, string nombre)
    {
        using var dlg = new SaveFileDialog { Filter = filtro, FileName = nombre };
        if (dlg.ShowDialog() != DialogResult.OK)
        {
            _aviso.Text = "Exportación cancelada.";
            return null;
        }
        return dlg.FileName;
    }

    private void ExportarCsv(object? sender, EventArgs e)
    {
        string? archivo = Elegir("CSV (*.csv)|*.csv", _tabla.Nombre.ToLowerInvariant() + ".csv");
        if (archivo == null) return;
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(",", _tabla.Columnas.Select(Escapar)));
        foreach (var fila in _tabla.Filas)
            sb.AppendLine(string.Join(",", fila.Select(v => Escapar(v?.ToString() ?? string.Empty))));
        File.WriteAllText(archivo, sb.ToString(), Encoding.UTF8);
        _aviso.Text = "CSV exportado correctamente.";
    }

    private void ExportarXlsx(object? sender, EventArgs e)
    {
        string? archivo = Elegir("Excel (*.xlsx)|*.xlsx", _tabla.Nombre.ToLowerInvariant() + ".xlsx");
        if (archivo == null) return;
        var filas = new List<IReadOnlyList<object?>> { _tabla.Columnas };
        filas.AddRange(_tabla.Filas);
        XlsxSimple.Guardar(archivo, _tabla.Nombre, filas);
        _aviso.Text = "Excel exportado correctamente.";
    }

    private void ExportarPdf(object? sender, EventArgs e)
    {
        string? archivo = Elegir("PDF (*.pdf)|*.pdf", _tabla.Nombre.ToLowerInvariant() + ".pdf");
        if (archivo == null) return;
        var lineas = new List<string> { _tabla.Nombre };
        foreach (var fila in _tabla.Filas)
            lineas.Add(string.Join(" | ", fila.Select(v => v?.ToString() ?? string.Empty)));
        PdfSimple.Guardar(archivo, _tabla.Nombre, lineas);
        _aviso.Text = "PDF exportado correctamente.";
    }

    private static string Escapar(string valor) =>
        valor.Contains(',') || valor.Contains('"') || valor.Contains('\n')
            ? "\"" + valor.Replace("\"", "\"\"") + "\""
            : valor;
}
