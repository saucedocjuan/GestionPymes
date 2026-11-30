using System.Drawing;
using System.Text;
using System.Windows.Forms;
using GestionPymes.Application.Servicios;
using GestionPymes.Domain;

namespace GestionPymes.UI;

/// <summary>Visor de auditoría: quién hizo qué y cuándo. No permite editar ni borrar.</summary>
public sealed class AuditoriaControl : UserControl
{
    private readonly ServiciosApp _app;
    private readonly DateTimePicker _desde = new() { Format = DateTimePickerFormat.Short, Width = 130 };
    private readonly DateTimePicker _hasta = new() { Format = DateTimePickerFormat.Short, Width = 130 };
    private readonly ComboBox _modulo = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 170 };
    private readonly TextBox _texto = new() { Width = 200 };
    private readonly DataGridView _grilla = new()
    {
        ReadOnly = true, AutoGenerateColumns = true, AllowUserToAddRows = false,
        Dock = DockStyle.Fill, BackgroundColor = Color.White, BorderStyle = BorderStyle.None
    };

    public AuditoriaControl(ServiciosApp app)
    {
        _app = app;
        var titulo = new Label
        {
            Text = "Auditoría", Dock = DockStyle.Top, Height = 46,
            Font = new Font("Segoe UI", 16, FontStyle.Bold),
            ForeColor = Color.FromArgb(30, 64, 110), Padding = new Padding(8, 6, 0, 0)
        };
        _desde.Value = _app.Reloj.Hoy.AddDays(-30);
        _hasta.Value = _app.Reloj.Hoy;
        _modulo.Items.Add("Todos");
        _modulo.Items.AddRange(Enum.GetValues<Modulo>().Select(m => m.ToString()).ToArray());
        _modulo.SelectedIndex = 0;

        var filtros = new FlowLayoutPanel
        {
            Dock = DockStyle.Top, Height = 58, Padding = new Padding(10, 4, 10, 2), BackColor = Color.White
        };
        filtros.Controls.AddRange(new Control[]
        {
            Etiqueta("Desde"), _desde, Etiqueta("Hasta"), _hasta, Etiqueta("Módulo"), _modulo,
            Etiqueta("Buscar"), _texto, Boton("Buscar", Buscar), Boton("Exportar CSV", Exportar)
        });

        var panel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 6, 10, 10) };
        panel.Controls.Add(_grilla);
        Controls.Add(panel);
        Controls.Add(filtros);
        Controls.Add(titulo);
        EstiloGrilla.Aplicar(_grilla);
        Buscar(null, EventArgs.Empty);
    }

    private static Label Etiqueta(string texto) => new()
    {
        Text = texto, AutoSize = true, Padding = new Padding(2, 10, 4, 0), Font = new Font("Segoe UI", 9)
    };

    private static Button Boton(string texto, EventHandler accion)
    {
        var b = new Button
        {
            Text = texto, Width = 120, Height = 30, Margin = new Padding(8, 6, 0, 0),
            FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(35, 90, 160), ForeColor = Color.White
        };
        b.FlatAppearance.BorderSize = 0;
        b.Click += accion;
        return b;
    }

    private Modulo? ModuloSeleccionado =>
        _modulo.SelectedIndex > 0 && Enum.TryParse<Modulo>(_modulo.SelectedItem?.ToString(), out var m) ? m : null;

    private void Buscar(object? sender, EventArgs e)
    {
        var acceso = _app.Auditoria.ExigirAcceso();
        if (!acceso)
        {
            MessageBox.Show(acceso.Error, "Acceso denegado", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        var filas = _app.Auditoria.Listar(_desde.Value, _hasta.Value, ModuloSeleccionado, _texto.Text)
            .Select(a => new
            {
                a.Fecha,
                Usuario = a.UsuarioNombre,
                Modulo = a.Modulo.ToString(),
                Accion = a.Accion.ToString(),
                a.Entidad,
                Id = a.EntidadId,
                a.Detalle
            }).ToList();
        _grilla.DataSource = null;
        _grilla.DataSource = filas;
    }

    private void Exportar(object? sender, EventArgs e)
    {
        var acceso = _app.Auditoria.ExigirAcceso();
        if (!acceso)
        {
            MessageBox.Show(acceso.Error, "Acceso denegado", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        using var dlg = new SaveFileDialog { Filter = "CSV|*.csv", FileName = "auditoria.csv" };
        if (dlg.ShowDialog() != DialogResult.OK) return;

        var sb = new StringBuilder();
        sb.AppendLine(string.Join(",", _grilla.Columns.Cast<DataGridViewColumn>().Select(c => Escapar(c.HeaderText))));
        foreach (DataGridViewRow fila in _grilla.Rows)
        {
            if (fila.IsNewRow) continue;
            sb.AppendLine(string.Join(",", fila.Cells.Cast<DataGridViewCell>()
                .Select(c => Escapar(c.Value?.ToString() ?? string.Empty))));
        }
        File.WriteAllText(dlg.FileName, sb.ToString(), Encoding.UTF8);
    }

    private static string Escapar(string valor) =>
        valor.Contains(',') || valor.Contains('"') ? "\"" + valor.Replace("\"", "\"\"") + "\"" : valor;
}
