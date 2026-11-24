using System.Drawing;
using System.Windows.Forms;

namespace GestionPymes.UI;

/// <summary>Cambio de contraseña del usuario actual. Puede ser obligatorio tras el primer acceso.</summary>
public sealed class FormCambiarClave : Form
{
    private readonly ServiciosApp _app;
    private readonly bool _obligatorio;
    private readonly TextBox _actual = new() { UseSystemPasswordChar = true, Width = 260 };
    private readonly TextBox _nueva = new() { UseSystemPasswordChar = true, Width = 260 };
    private readonly TextBox _confirmar = new() { UseSystemPasswordChar = true, Width = 260 };
    private readonly Label _aviso = new() { ForeColor = Color.FromArgb(180, 60, 60), AutoSize = true, MaximumSize = new Size(360, 0) };

    public FormCambiarClave(ServiciosApp app, bool obligatorio)
    {
        _app = app;
        _obligatorio = obligatorio;
        Text = obligatorio ? "Contraseña inicial — cambio obligatorio" : "Cambiar contraseña";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(430, obligatorio ? 288 : 260);
        BackColor = Color.FromArgb(246, 248, 251);

        var titulo = new Label
        {
            Text = obligatorio ? "Debe establecer su propia contraseña" : "Cambiar contraseña",
            Font = new Font("Segoe UI", 15, FontStyle.Bold), ForeColor = Color.FromArgb(30, 64, 110),
            AutoSize = true, Location = new Point(24, 18)
        };
        var explicacion = new Label
        {
            Text = obligatorio
                ? "La contraseña de fábrica no es segura. No podrá acceder al sistema hasta cambiarla."
                : "Use al menos 8 caracteres y una contraseña distinta de la actual.",
            Font = new Font("Segoe UI", 9), ForeColor = Color.FromArgb(100, 110, 125),
            MaximumSize = new Size(380, 0), AutoSize = true, Location = new Point(24, 48)
        };

        var tabla = new TableLayoutPanel
        {
            Location = new Point(24, obligatorio ? 92 : 84), Size = new Size(380, 108),
            ColumnCount = 2, RowCount = 3
        };
        tabla.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
        tabla.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < 3; i++) tabla.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        tabla.Controls.Add(Etiqueta("Contraseña actual"), 0, 0);
        tabla.Controls.Add(_actual, 1, 0);
        tabla.Controls.Add(Etiqueta("Nueva contraseña"), 0, 1);
        tabla.Controls.Add(_nueva, 1, 1);
        tabla.Controls.Add(Etiqueta("Confirmar nueva"), 0, 2);
        tabla.Controls.Add(_confirmar, 1, 2);

        var aceptar = new Button
        {
            Text = "Guardar contraseña", Location = new Point(24, obligatorio ? 214 : 206),
            Size = new Size(180, 34), BackColor = Color.FromArgb(35, 90, 160),
            ForeColor = Color.White, FlatStyle = FlatStyle.Flat
        };
        aceptar.FlatAppearance.BorderSize = 0;
        aceptar.Click += (_, _) => Aplicar();

        var cancelar = new Button
        {
            Text = obligatorio ? "Salir del sistema" : "Cancelar",
            Location = new Point(214, obligatorio ? 214 : 206), Size = new Size(150, 34),
            FlatStyle = FlatStyle.Flat, ForeColor = Color.FromArgb(90, 100, 115)
        };
        cancelar.FlatAppearance.BorderSize = 0;
        cancelar.Click += (_, _) =>
        {
            if (_obligatorio && MessageBox.Show("Sin el cambio de contraseña no puede ingresar. ¿Salir?",
                    "Cambio obligatorio", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                return;
            DialogResult = DialogResult.Cancel;
            Close();
        };

        _aviso.Location = new Point(24, obligatorio ? 254 : 246);
        Controls.AddRange(new Control[] { titulo, explicacion, tabla, aceptar, cancelar, _aviso });
        AcceptButton = aceptar;
        CancelButton = cancelar;
        _actual.Focus();
    }

    private static Label Etiqueta(string texto) => new()
    {
        Text = texto, TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill,
        Font = new Font("Segoe UI", 9)
    };

    private void Aplicar()
    {
        _aviso.Text = string.Empty;
        var resultado = _app.Usuarios.CambiarMiPassword(_actual.Text, _nueva.Text, _confirmar.Text);
        if (!resultado)
        {
            _aviso.Text = resultado.Error;
            return;
        }
        DialogResult = DialogResult.OK;
        Close();
    }
}
