using System.Drawing;
using System.Windows.Forms;
using GestionPymes.Application.Authorization;
using GestionPymes.Domain.Common;
using GestionPymes.Domain.Entities;

namespace GestionPymes.UI;

public sealed class FormLogin : Form
{
    private readonly ServiciosApp _app;
    private readonly TextBox _usuario = new();
    private readonly TextBox _clave = new() { UseSystemPasswordChar = true };
    private readonly ComboBox _empresa = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Button _entrar = new() { Text = "Iniciar sesión" };
    private readonly Label _aviso = new() { ForeColor = Color.FromArgb(180, 60, 60), MaximumSize = new Size(360, 0), AutoSize = true };

    public FormLogin(ServiciosApp app)
    {
        _app = app;
        Text = "Gestión PYME — Iniciar sesión";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        ClientSize = new Size(400, 324);
        BackColor = Color.FromArgb(246, 248, 251);

        var titulo = new Label
        {
            Text = "GESTIÓN PYME", Font = new Font("Segoe UI", 20, FontStyle.Bold),
            ForeColor = Color.FromArgb(30, 64, 110), AutoSize = true, Location = new Point(28, 22)
        };
        var subtitulo = new Label
        {
            Text = "Facturación, stock y cuentas en un solo lugar",
            Font = new Font("Segoe UI", 9), ForeColor = Color.FromArgb(100, 110, 125),
            AutoSize = true, Location = new Point(30, 60)
        };

        var tabla = new TableLayoutPanel
        {
            Location = new Point(28, 96), Size = new Size(344, 84), ColumnCount = 2, RowCount = 2
        };
        tabla.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32));
        tabla.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 68));
        tabla.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        tabla.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        tabla.Controls.Add(new Label { Text = "Usuario", TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill }, 0, 0);
        tabla.Controls.Add(_usuario, 1, 0);
        tabla.Controls.Add(new Label { Text = "Contraseña", TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill }, 0, 1);
        tabla.Controls.Add(_clave, 1, 1);
        foreach (var c in new Control[] { _usuario, _clave })
        {
            c.Dock = DockStyle.Fill;
            c.Font = new Font("Segoe UI", 10);
            c.Padding = new Padding(4);
        }

        var empresas = _app.Empresas.ListarActivas();
        _empresa.DataSource = empresas;
        _empresa.DisplayMember = nameof(Empresa.Nombre);
        _empresa.ValueMember = nameof(Empresa.Id);
        _empresa.Location = new Point(28, 186);
        _empresa.Size = new Size(344, 28);
        _empresa.Font = new Font("Segoe UI", 9);
        var etiquetaEmpresa = new Label
        {
            Text = "Empresa", Font = new Font("Segoe UI", 9), ForeColor = Color.FromArgb(100, 110, 125),
            AutoSize = true, Location = new Point(28, 168)
        };

        _entrar.Location = new Point(28, 222);
        _entrar.Size = new Size(344, 36);
        _entrar.BackColor = Color.FromArgb(35, 90, 160);
        _entrar.ForeColor = Color.White;
        _entrar.FlatStyle = FlatStyle.Flat;
        _entrar.FlatAppearance.BorderSize = 0;
        _entrar.Click += (_, _) => Ingresar();

        _aviso.Location = new Point(28, 268);
        var pista = new Label
        {
            Text = "Acceso inicial: admin / Admin1234! — se pedirá cambiar la contraseña",
            Font = new Font("Segoe UI", 8), ForeColor = Color.FromArgb(130, 140, 155),
            AutoSize = true, Location = new Point(28, 290)
        };

        Controls.AddRange(new Control[]
        {
            titulo, subtitulo, tabla, etiquetaEmpresa, _empresa, _entrar, _aviso, pista
        });
        AcceptButton = _entrar;
        _usuario.Focus();
    }

    private void Ingresar()
    {
        _aviso.Text = string.Empty;
        if (_empresa.SelectedValue is int empresaId) ContextoEmpresa.Id = empresaId;
        Permisos.ConfigurarModulosActivos(_app.Configuracion.LeerModulosActivos());

        var resultado = _app.Auth.Iniciar(_usuario.Text, _clave.Text);
        if (!resultado)
        {
            _aviso.Text = resultado.Error;
            _clave.SelectAll();
            _clave.Focus();
            return;
        }

        if (resultado.Valor?.DebeCambiarPassword == true)
        {
            using var cambiar = new FormCambiarClave(_app, obligatorio: true);
            if (cambiar.ShowDialog(this) != DialogResult.OK)
            {
                _app.Auth.Cerrar();
                _clave.Clear();
                _aviso.Text = "Debe cambiar la contraseña inicial para ingresar.";
                return;
            }
        }

        Hide();
        DialogResult respuesta;
        using (var principal = new FormPrincipal(_app))
            respuesta = principal.ShowDialog(this);

        _app.Auth.Cerrar();
        if (respuesta == DialogResult.Retry)
        {
            _clave.Clear();
            _aviso.Text = string.Empty;
            Show();
            _usuario.Focus();
            return;
        }

        DialogResult = DialogResult.OK;
        Close();
    }
}
