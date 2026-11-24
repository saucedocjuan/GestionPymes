using System.Drawing;
using System.Windows.Forms;

namespace GestionPymes.UI;

public sealed class FormCadenaConexion : Form
{
    private readonly TextBox _cadena;

    public FormCadenaConexion(string? actual)
    {
        Text = "Conexión a PostgreSQL";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(560, 220);
        BackColor = Color.FromArgb(246, 248, 251);

        var titulo = new Label
        {
            Text = "Cadena de conexión", Font = new Font("Segoe UI", 14, FontStyle.Bold),
            ForeColor = Color.FromArgb(30, 64, 110), AutoSize = true, Location = new Point(20, 16)
        };
        var nota = new Label
        {
            Text = "Ejemplo: Host=localhost;Port=5432;Database=gestionpymes;Username=gestion;Password=***",
            Font = new Font("Segoe UI", 8), ForeColor = Color.FromArgb(110, 120, 135),
            AutoSize = true, Location = new Point(20, 46)
        };
        _cadena = new TextBox
        {
            Text = actual ?? string.Empty, Multiline = true, ScrollBars = ScrollBars.Vertical,
            Location = new Point(20, 70), Size = new Size(520, 72), Font = new Font("Consolas", 9)
        };
        var aceptar = new Button
        {
            Text = "Probar, aplicar migraciones y guardar", DialogResult = DialogResult.OK,
            Location = new Point(20, 158), Size = new Size(280, 34),
            BackColor = Color.FromArgb(35, 90, 160), ForeColor = Color.White, FlatStyle = FlatStyle.Flat
        };
        aceptar.FlatAppearance.BorderSize = 0;
        var cancelar = new Button
        {
            Text = "Cancelar", DialogResult = DialogResult.Cancel,
            Location = new Point(310, 158), Size = new Size(120, 34), FlatStyle = FlatStyle.Flat
        };
        cancelar.FlatAppearance.BorderSize = 0;
        Controls.AddRange(new Control[] { titulo, nota, _cadena, aceptar, cancelar });
        AcceptButton = aceptar;
        CancelButton = cancelar;
    }

    public string Cadena => _cadena.Text.Trim();
}
