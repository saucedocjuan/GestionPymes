using System.Drawing;
using System.Windows.Forms;

namespace GestionPymes.UI;

public sealed class FormBackupProgramado : Form
{
    private readonly ServiciosApp _app;
    private readonly CheckBox _activo = new() { Text = "Backup automático activo" };
    private readonly NumericUpDown _frecuencia = new() { Minimum = 1, Maximum = 720, Value = 24 };
    private readonly NumericUpDown _retencion = new() { Minimum = 1, Maximum = 365, Value = 7 };
    private readonly TextBox _destino = new();

    public FormBackupProgramado(ServiciosApp app)
    {
        _app = app;
        Text = "Backup programado";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(560, 220);

        var configuracion = _app.Backup.Actual;
        _activo.Checked = configuracion?.Activo ?? false;
        if (configuracion != null)
        {
            _frecuencia.Value = Math.Clamp(configuracion.FrecuenciaHoras, 1, 720);
            _retencion.Value = Math.Clamp(configuracion.Retencion, 1, 365);
            _destino.Text = configuracion.Destino;
        }

        var tabla = new TableLayoutPanel
        {
            Dock = DockStyle.Top, Height = 140, ColumnCount = 2, RowCount = 4, Padding = new Padding(14)
        };
        tabla.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
        tabla.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        tabla.Controls.Add(_activo, 0, 0);
        tabla.SetColumnSpan(_activo, 2);
        tabla.Controls.Add(new Label { Text = "Cada (horas)", TextAlign = ContentAlignment.MiddleLeft }, 0, 1);
        tabla.Controls.Add(_frecuencia, 1, 1);
        tabla.Controls.Add(new Label { Text = "Retener (copias)", TextAlign = ContentAlignment.MiddleLeft }, 0, 2);
        tabla.Controls.Add(_retencion, 1, 2);
        tabla.Controls.Add(new Label { Text = "Destino", TextAlign = ContentAlignment.MiddleLeft }, 0, 3);
        tabla.Controls.Add(_destino, 1, 3);

        var guardar = new Button { Text = "Guardar", DialogResult = DialogResult.OK, Location = new Point(14, 160), Width = 110 };
        guardar.Click += (_, _) =>
        {
            var resultado = _app.Backup.Configurar(_activo.Checked, (int)_frecuencia.Value,
                _destino.Text, (int)_retencion.Value);
            if (!resultado)
            {
                MessageBox.Show(resultado.Error, "Backup programado", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                DialogResult = DialogResult.None;
            }
        };
        var ejecutar = new Button { Text = "Respaldar ahora", Location = new Point(140, 160), Width = 140 };
        ejecutar.Click += (_, _) =>
        {
            var resultado = _app.Backup.Ejecutar();
            MessageBox.Show(resultado ? "Respaldo creado y verificado." : resultado.Error, "Backup",
                MessageBoxButtons.OK, resultado ? MessageBoxIcon.Information : MessageBoxIcon.Error);
        };
        var cerrar = new Button { Text = "Cerrar", DialogResult = DialogResult.Cancel, Location = new Point(440, 160), Width = 90 };

        Controls.Add(guardar);
        Controls.Add(ejecutar);
        Controls.Add(cerrar);
        Controls.Add(tabla);
    }
}
