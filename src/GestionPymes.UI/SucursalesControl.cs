using System.Drawing;
using System.Windows.Forms;
using GestionPymes.Application.Abstractions;
using GestionPymes.Domain.Entities;

namespace GestionPymes.UI;

public sealed class SucursalesControl : UserControl
{
    private readonly ServiciosApp _app;
    private readonly DataGridView _grilla = new()
    {
        ReadOnly = true, AutoGenerateColumns = true, AllowUserToAddRows = false,
        Dock = DockStyle.Fill, BackgroundColor = Color.White, BorderStyle = BorderStyle.None,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect
    };
    private readonly Label _estado = new()
    {
        Text = string.Empty, Dock = DockStyle.Top, Height = 28, AutoSize = false,
        TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(12, 0, 0, 0),
        Font = new Font("Segoe UI", 9), ForeColor = Color.FromArgb(35, 90, 160)
    };

    public SucursalesControl(ServiciosApp app)
    {
        _app = app;
        var titulo = new Label
        {
            Text = "Sucursales y sincronización", Dock = DockStyle.Top, Height = 46,
            Font = new Font("Segoe UI", 16, FontStyle.Bold), ForeColor = Color.FromArgb(30, 64, 110),
            Padding = new Padding(8, 6, 0, 0)
        };
        var acciones = new FlowLayoutPanel
        {
            Dock = DockStyle.Top, Height = 54, Padding = new Padding(10, 6, 10, 2), BackColor = Color.White
        };
        acciones.Controls.AddRange(new Control[]
        {
            Boton("Subir datos", (_, _) => Sincronizar(true)),
            Boton("Bajar datos", (_, _) => Sincronizar(false))
        });

        var panel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 6, 10, 10) };
        panel.Controls.Add(_grilla);
        Controls.Add(panel);
        Controls.Add(_estado);
        Controls.Add(acciones);
        Controls.Add(titulo);
        Refrescar();
    }

    private static Button Boton(string texto, EventHandler accion)
    {
        var b = new Button
        {
            Text = texto, Width = 130, Height = 30, Margin = new Padding(8, 6, 0, 0),
            FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(35, 90, 160), ForeColor = Color.White
        };
        b.FlatAppearance.BorderSize = 0;
        b.Click += accion;
        return b;
    }

    private Sucursal? Seleccionada()
    {
        if (_grilla.CurrentRow?.Cells["Id"]?.Value is not int id) return null;
        return _app.UoW.Sucursales.Obtener(id);
    }

    private void Refrescar()
    {
        _grilla.DataSource = null;
        _grilla.DataSource = _app.UoW.Sucursales.Listar()
            .OrderBy(s => s.Codigo)
            .Select(s => new
            {
                s.Id, s.Codigo, s.Nombre, s.Activo,
                UltimaSincronizacion = s.UltimaSincronizacion?.ToString("g") ?? "—"
            })
            .ToList();
        if (_grilla.Columns["Id"] is { } columna) columna.Visible = false;
    }

    private void Sincronizar(bool subir)
    {
        var datos = FormSincronizacion.Pedir(subir ? "Subir datos" : "Bajar datos",
            Seleccionada()?.Codigo ?? string.Empty);
        if (datos == null) return;
        if (string.IsNullOrWhiteSpace(datos.Url) || string.IsNullOrWhiteSpace(datos.ApiKey)
            || string.IsNullOrWhiteSpace(datos.Codigo))
        {
            MostrarEstado("Complete la URL, la API key y el código de sucursal.", true);
            return;
        }

        var resultado = subir
            ? _app.Sincronizacion.Subir(datos.Url, datos.ApiKey, datos.Codigo)
            : _app.Sincronizacion.Bajar(datos.Url, datos.ApiKey, datos.Codigo);
        if (!resultado)
        {
            MostrarEstado(resultado.Error, true);
            return;
        }
        MostrarEstado(subir ? "Datos subidos correctamente." : "Datos bajados correctamente.", false);
        Refrescar();
    }

    private void MostrarEstado(string mensaje, bool error)
    {
        _estado.Text = mensaje;
        _estado.ForeColor = error ? Color.FromArgb(170, 50, 50) : Color.FromArgb(35, 90, 160);
    }

    private sealed class FormSincronizacion : Form
    {
        private readonly TextBox _url = new() { Dock = DockStyle.Fill };
        private readonly TextBox _apiKey = new() { Dock = DockStyle.Fill, UseSystemPasswordChar = true };
        private readonly TextBox _codigo = new() { Dock = DockStyle.Fill };

        internal sealed class Datos
        {
            internal string Url { get; }
            internal string ApiKey { get; }
            internal string Codigo { get; }

            internal Datos(string url, string apiKey, string codigo)
            {
                Url = url;
                ApiKey = apiKey;
                Codigo = codigo;
            }
        }

        private FormSincronizacion(string titulo, string codigoSugerido)
        {
            Text = titulo;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = false;
            MaximizeBox = false;
            ClientSize = new Size(440, 176);
            _url.Text = "http://localhost:5080";
            _codigo.Text = codigoSugerido;

            var tabla = new TableLayoutPanel
            {
                Dock = DockStyle.Top, Height = 122, ColumnCount = 2, Padding = new Padding(12)
            };
            tabla.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
            tabla.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            string[] etiquetas = { "URL", "API key", "Código" };
            TextBox[] cajas = { _url, _apiKey, _codigo };
            for (int i = 0; i < etiquetas.Length; i++)
            {
                tabla.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
                tabla.Controls.Add(new Label
                {
                    Text = etiquetas[i], Dock = DockStyle.Fill,
                    TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI", 9)
                }, 0, i);
                tabla.Controls.Add(cajas[i], 1, i);
            }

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

        internal static Datos? Pedir(string titulo, string codigoSugerido)
        {
            using var formulario = new FormSincronizacion(titulo, codigoSugerido);
            return formulario.ShowDialog() != DialogResult.OK
                ? null
                : new Datos(formulario._url.Text.Trim(), formulario._apiKey.Text.Trim(),
                    formulario._codigo.Text.Trim());
        }
    }
}
