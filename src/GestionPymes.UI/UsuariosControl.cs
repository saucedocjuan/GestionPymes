using System.Drawing;
using System.Windows.Forms;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;

namespace GestionPymes.UI;

public sealed class UsuariosControl : UserControl
{
    private readonly ServiciosApp _app;
    private readonly DataGridView _grilla = new() { ReadOnly = true, AutoGenerateColumns = true, AllowUserToAddRows = false, Dock = DockStyle.Fill, BackgroundColor = Color.White, BorderStyle = BorderStyle.None, SelectionMode = DataGridViewSelectionMode.FullRowSelect };
    private readonly TextBox _nombreUsuario = new() { Width = 160 };
    private readonly TextBox _nombre = new() { Width = 200 };
    private readonly ComboBox _rol = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
    private readonly CheckBox _activo = new() { Text = "Activo", Checked = true, AutoSize = true };
    private readonly TextBox _clave = new() { Width = 160, UseSystemPasswordChar = true };
    private readonly TextBox _confirmar = new() { Width = 160, UseSystemPasswordChar = true };
    private int _idActual;

    public UsuariosControl(ServiciosApp app)
    {
        _app = app;
        var titulo = new Label { Text = "Usuarios y roles", Dock = DockStyle.Top, Height = 46, Font = new Font("Segoe UI", 16, FontStyle.Bold), ForeColor = Color.FromArgb(30, 64, 110), Padding = new Padding(8, 6, 0, 0) };
        var editor = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 100, Padding = new Padding(10, 2, 10, 2), BackColor = Color.White };
        _rol.DataSource = Enum.GetValues<Rol>();
        editor.Controls.AddRange(new Control[]
        {
            Etiqueta("Usuario"), _nombreUsuario, Etiqueta("Nombre"), _nombre, Etiqueta("Rol"), _rol, _activo,
            Etiqueta("Contraseña"), _clave, Etiqueta("Confirmar"), _confirmar,
            Boton("Nuevo", (_, _) => Limpiar()), Boton("Guardar", (_, _) => Guardar()), Boton("Eliminar", (_, _) => Eliminar())
        });
        var panel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 6, 10, 10) };
        panel.Controls.Add(_grilla);
        Controls.Add(panel);
        Controls.Add(editor);
        Controls.Add(titulo);
        _grilla.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex < 0 || e.RowIndex >= _grilla.Rows.Count) return;
            if (_grilla.Rows[e.RowIndex].DataBoundItem is not Usuario u) return;
            _idActual = u.Id;
            _nombreUsuario.Text = u.NombreUsuario;
            _nombre.Text = u.Nombre;
            _rol.SelectedItem = u.Rol;
            _activo.Checked = u.Activo;
            _clave.Clear();
            _confirmar.Clear();
        };
        EstiloGrilla.Aplicar(_grilla);
        Refrescar();
    }

    private static Label Etiqueta(string texto) => new() { Text = texto, AutoSize = true, Padding = new Padding(2, 10, 4, 0), Font = new Font("Segoe UI", 9) };

    private static Button Boton(string texto, EventHandler accion)
    {
        var b = new Button { Text = texto, Width = 90, Height = 30, Margin = new Padding(8, 6, 0, 0), FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(35, 90, 160), ForeColor = Color.White };
        b.FlatAppearance.BorderSize = 0;
        b.Click += accion;
        return b;
    }

    private void Refrescar()
    {
        _grilla.DataSource = null;
        _grilla.DataSource = _app.Usuarios.Listar().Select(u => new
        {
            u.Id, u.NombreUsuario, u.Nombre, Rol = u.Rol.ToString(), u.Activo, u.UltimoAcceso
        }).ToList();
    }

    private void Limpiar()
    {
        _idActual = 0;
        _nombreUsuario.Clear();
        _nombre.Clear();
        _clave.Clear();
        _confirmar.Clear();
        _activo.Checked = true;
    }

    private void Guardar()
    {
        var usuario = new Usuario
        {
            Id = _idActual,
            NombreUsuario = _nombreUsuario.Text,
            Nombre = _nombre.Text,
            Rol = (Rol)_rol.SelectedItem!,
            Activo = _activo.Checked
        };
        var resultado = _app.Usuarios.Guardar(usuario, _clave.Text, _confirmar.Text);
        if (!resultado)
        {
            MessageBox.Show(resultado.Error, "No se pudo guardar", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        Limpiar();
        Refrescar();
    }

    private void Eliminar()
    {
        if (_idActual == 0) { MessageBox.Show("Seleccione un usuario.", "Eliminar", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
        if (MessageBox.Show("¿Eliminar el usuario seleccionado?", "Confirmar", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        var resultado = _app.Usuarios.Eliminar(_idActual);
        if (!resultado) MessageBox.Show(resultado.Error, "No se pudo eliminar", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        Limpiar();
        Refrescar();
    }
}
