using System.Data;
using System.Drawing;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;
using GestionPymes.Domain;

namespace GestionPymes.UI;

public sealed class ReportesAvanzadosControl : UserControl
{
    private readonly ServiciosApp _app;
    private readonly DateTimePicker _desde = new() { Format = DateTimePickerFormat.Short, Width = 130 };
    private readonly DateTimePicker _hasta = new() { Format = DateTimePickerFormat.Short, Width = 130 };
    private readonly DataGridView _resultados = NuevaGrilla();
    private readonly DataGridView _guardados = NuevaGrilla();
    private string _ultimoTipo = "kpis";

    public ReportesAvanzadosControl(ServiciosApp app)
    {
        _app = app;
        var titulo = new Label
        {
            Text = "Reportes avanzados", Dock = DockStyle.Top, Height = 46,
            Font = new Font("Segoe UI", 16, FontStyle.Bold), ForeColor = Color.FromArgb(30, 64, 110),
            Padding = new Padding(8, 6, 0, 0)
        };
        _desde.Value = new DateTime(_app.Reloj.Hoy.Year, _app.Reloj.Hoy.Month, 1);
        _hasta.Value = _app.Reloj.Hoy;

        var acciones = new FlowLayoutPanel
        {
            Dock = DockStyle.Top, Height = 54, Padding = new Padding(10, 6, 10, 2), BackColor = Color.White
        };
        acciones.Controls.AddRange(new Control[]
        {
            Etiqueta("Desde"), _desde, Etiqueta("Hasta"), _hasta,
            Boton("Calcular KPIs", CalcularKpis),
            Boton("Ventas por producto", VentasPorProducto),
            Boton("Guardar reporte", GuardarReporte),
            Boton("Abrir guardado", AbrirGuardado),
            Boton("Eliminar guardado", EliminarGuardado),
            Boton("Exportar CSV", ExportarCsv)
        });

        var split = new SplitContainer
        {
            Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterDistance = 280, BackColor = Color.White
        };
        split.Panel1.Controls.Add(PanelGrilla(_resultados, "Resultados"));
        split.Panel2.Controls.Add(PanelGrilla(_guardados, "Reportes guardados"));
        var cuerpo = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 6, 10, 10) };
        cuerpo.Controls.Add(split);

        Controls.Add(cuerpo);
        Controls.Add(acciones);
        Controls.Add(titulo);
        RefrescarGuardados();
    }

    private static Label Etiqueta(string texto) => new()
    {
        Text = texto, AutoSize = true, Padding = new Padding(2, 10, 4, 0), Font = new Font("Segoe UI", 9)
    };

    private static DataGridView NuevaGrilla()
    {
        var grilla = new DataGridView
        {
            ReadOnly = true, AutoGenerateColumns = true, AllowUserToAddRows = false,
            Dock = DockStyle.Fill, BackgroundColor = Color.White, BorderStyle = BorderStyle.None,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect
        };
        EstiloGrilla.Aplicar(grilla);
        return grilla;
    }

    private static Panel PanelGrilla(DataGridView grilla, string texto)
    {
        var panel = new Panel { Dock = DockStyle.Fill };
        panel.Controls.Add(grilla);
        panel.Controls.Add(new Label
        {
            Text = texto, Dock = DockStyle.Top, Height = 24, Font = new Font("Segoe UI", 9, FontStyle.Bold),
            ForeColor = Color.FromArgb(30, 64, 110), Padding = new Padding(4, 4, 0, 0)
        });
        return panel;
    }

    private static Button Boton(string texto, EventHandler accion)
    {
        var b = new Button
        {
            Text = texto, Width = texto.Length > 15 ? 165 : 130, Height = 30,
            Margin = new Padding(8, 6, 0, 0), FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(35, 90, 160), ForeColor = Color.White
        };
        b.FlatAppearance.BorderSize = 0;
        b.Click += accion;
        return b;
    }

    private void CalcularKpis(object? sender, EventArgs e)
    {
        try
        {
            _ultimoTipo = "kpis";
            LlenarGrilla(_resultados, _app.Reportes.Kpis(_desde.Value.Date, _hasta.Value.Date));
        }
        catch (Exception ex)
        {
            MessageBox.Show("No se pudieron calcular los KPIs: " + ex.Message, "Reportes avanzados",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void VentasPorProducto(object? sender, EventArgs e)
    {
        try
        {
            _ultimoTipo = "ventas-producto";
            LlenarGrilla(_resultados, _app.Reportes.VentasPorProducto(_desde.Value.Date, _hasta.Value.Date));
        }
        catch (Exception ex)
        {
            MessageBox.Show("No se pudo generar 'Ventas por producto': " + ex.Message, "Reportes avanzados",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void GuardarReporte(object? sender, EventArgs e)
    {
        var nombre = FormEntradaReporte.Pedir("Guardar reporte");
        if (nombre == null) return;
        var filtros = JsonSerializer.Serialize(new
        {
            tipoReporte = _ultimoTipo,
            desde = _desde.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            hasta = _hasta.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        });
        try
        {
            var resultado = _app.Reportes.GuardarReporte(nombre, Modulo.Reportes, filtros);
            MessageBox.Show(Exito(resultado) ? "Reporte guardado." : MensajeError(resultado, "No se pudo guardar el reporte."),
                "Reportes avanzados", MessageBoxButtons.OK,
                Exito(resultado) ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            if (Exito(resultado)) RefrescarGuardados();
        }
        catch (Exception ex)
        {
            MessageBox.Show("No se pudo guardar el reporte: " + ex.Message, "Reportes avanzados",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void RefrescarGuardados()
    {
        try
        {
            LlenarGrilla(_guardados, _app.Reportes.ReportesGuardados());
        }
        catch (Exception ex)
        {
            MessageBox.Show("No se pudieron listar los reportes guardados: " + ex.Message,
                "Reportes avanzados", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void AbrirGuardado(object? sender, EventArgs e)
    {
        if (_guardados.CurrentRow?.Cells["Id"]?.Value is not int id)
        {
            MessageBox.Show("Seleccione un reporte guardado.", "Reportes avanzados",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        try
        {
            var guardado = _app.Reportes.ReportesGuardados().FirstOrDefault(r => r.Id == id);
            if (guardado == null) return;
            using var documento = JsonDocument.Parse(guardado.FiltrosJson);
            var raiz = documento.RootElement;
            if (raiz.TryGetProperty("desde", out var desde) && DateTime.TryParse(desde.GetString(),
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var fechaDesde))
                _desde.Value = Limitar(fechaDesde, _desde);
            if (raiz.TryGetProperty("hasta", out var hasta) && DateTime.TryParse(hasta.GetString(),
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var fechaHasta))
                _hasta.Value = Limitar(fechaHasta, _hasta);
            _ultimoTipo = raiz.TryGetProperty("tipoReporte", out var tipo)
                ? tipo.GetString() ?? "kpis" : "kpis";
            if (_ultimoTipo == "ventas-producto") VentasPorProducto(sender, e);
            else CalcularKpis(sender, e);
        }
        catch (Exception ex)
        {
            MessageBox.Show("No se pudo abrir el reporte guardado: " + ex.Message, "Reportes avanzados",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private static DateTime Limitar(DateTime fecha, DateTimePicker control) =>
        fecha < control.MinDate ? control.MinDate : fecha > control.MaxDate ? control.MaxDate : fecha;

    private void EliminarGuardado(object? sender, EventArgs e)
    {
        if (_guardados.CurrentRow?.Cells["Id"]?.Value is not int id)
        {
            MessageBox.Show("Seleccione un reporte guardado.", "Reportes avanzados",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var resultado = _app.Reportes.EliminarReporte(id);
        MessageBox.Show(Exito(resultado) ? "Reporte eliminado." : MensajeError(resultado, "No se pudo eliminar."),
            "Reportes avanzados", MessageBoxButtons.OK,
            Exito(resultado) ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        if (Exito(resultado)) RefrescarGuardados();
    }

    private void ExportarCsv(object? sender, EventArgs e)
    {
        if (_resultados.DataSource is not DataTable tabla || tabla.Rows.Count == 0)
        {
            MessageBox.Show("No hay resultados para exportar.", "Reportes avanzados",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        using var dialogo = new SaveFileDialog
        {
            Filter = "Archivo CSV (*.csv)|*.csv", FileName = "gestionpymes-reporte.csv"
        };
        if (dialogo.ShowDialog() != DialogResult.OK) return;
        try
        {
            var texto = new StringBuilder();
            texto.AppendLine(string.Join(",", tabla.Columns.Cast<DataColumn>().Select(c => Escapar(c.ColumnName))));
            foreach (DataRow fila in tabla.Rows)
                texto.AppendLine(string.Join(",", fila.ItemArray.Select(Escapar)));
            File.WriteAllText(dialogo.FileName, texto.ToString(), Encoding.UTF8);
            MessageBox.Show("Reporte exportado.", "Reportes avanzados",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show("No se pudo exportar: " + ex.Message, "Reportes avanzados",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private static string Escapar(object? valor)
    {
        string texto = valor?.ToString() ?? string.Empty;
        return texto.Contains(',') || texto.Contains('"') || texto.Contains('\n')
            ? "\"" + texto.Replace("\"", "\"\"") + "\"" : texto;
    }

    private static void LlenarGrilla(DataGridView grilla, object? datos)
    {
        grilla.DataSource = null;
        var filas = new List<object?>();
        if (datos is System.Collections.IEnumerable enumerable && datos is not string)
            filas.AddRange(enumerable.Cast<object?>().Take(1000));
        else if (datos != null)
            filas.Add(datos);

        var modelo = filas.FirstOrDefault(f => f is not null);
        if (modelo == null)
        {
            grilla.DataSource = new[] { new { Resultado = "Sin datos" } };
            return;
        }

        var propiedades = modelo.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.CanRead && p.GetIndexParameters().Length == 0)
            .OrderBy(p => p.MetadataToken).Take(16).ToList();
        var tabla = new DataTable();
        foreach (var propiedad in propiedades) tabla.Columns.Add(propiedad.Name, typeof(string));
        foreach (var fila in filas.Where(f => f is not null))
            tabla.Rows.Add(propiedades.Select(p => (object?)Texto(p.GetValue(fila))).ToArray());
        grilla.DataSource = tabla;
    }

    private static string Texto(object? valor) => valor switch
    {
        null => string.Empty,
        DateTime fecha => fecha.ToString("g", CultureInfo.CurrentCulture),
        decimal numero => numero.ToString("N2", CultureInfo.CurrentCulture),
        IFormattable formateable => formateable.ToString(null, CultureInfo.CurrentCulture) ?? string.Empty,
        _ => valor.ToString() ?? string.Empty
    };

    private static bool Exito(object? resultado) =>
        resultado?.GetType().GetProperty("Exito")?.GetValue(resultado) is bool exito && exito;

    private static string MensajeError(object? resultado, string porDefecto) =>
        resultado?.GetType().GetProperty("Error")?.GetValue(resultado) as string is { Length: > 0 } error
            ? error : porDefecto;

    private sealed class FormEntradaReporte : Form
    {
        private readonly TextBox _nombre = new() { Dock = DockStyle.Fill };

        private FormEntradaReporte()
        {
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = false;
            MaximizeBox = false;
            ClientSize = new Size(400, 108);

            var tabla = new TableLayoutPanel { Dock = DockStyle.Top, Height = 44, ColumnCount = 2, Padding = new Padding(12) };
            tabla.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
            tabla.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            tabla.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            tabla.Controls.Add(new Label
            {
                Text = "Nombre", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI", 9)
            }, 0, 0);
            tabla.Controls.Add(_nombre, 1, 0);

            var aceptar = new Button
            {
                Text = "Aceptar", DialogResult = DialogResult.OK, Width = 84, Height = 30,
                Location = new Point(ClientSize.Width - 180, ClientSize.Height - 40)
            };
            var cancelar = new Button
            {
                Text = "Cancelar", DialogResult = DialogResult.Cancel, Width = 84, Height = 30,
                Location = new Point(ClientSize.Width - 92, ClientSize.Height - 40)
            };
            AcceptButton = aceptar;
            CancelButton = cancelar;
            Controls.Add(aceptar);
            Controls.Add(cancelar);
            Controls.Add(tabla);
        }

        internal static string? Pedir(string titulo)
        {
            using var formulario = new FormEntradaReporte { Text = titulo };
            return formulario.ShowDialog() != DialogResult.OK || string.IsNullOrWhiteSpace(formulario._nombre.Text)
                ? null
                : formulario._nombre.Text.Trim();
        }
    }
}
