using System.Drawing;
using System.Windows.Forms;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;

namespace GestionPymes.UI;

public sealed class InventarioControl : UserControl
{
    private readonly ServiciosApp _app;
    private readonly ComboBox _producto = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 280 };
    private readonly ComboBox _tipo = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
    private readonly NumericUpDown _cantidad = new() { DecimalPlaces = 2, Minimum = 0, Maximum = 1_000_000m, Width = 120 };
    private readonly TextBox _motivo = new() { Width = 220 };
    private readonly TextBox _documento = new() { Width = 140 };
    private readonly DataGridView _grilla = new() { ReadOnly = true, AutoGenerateColumns = true, AllowUserToAddRows = false, Dock = DockStyle.Fill, BackgroundColor = Color.White, BorderStyle = BorderStyle.None };

    public InventarioControl(ServiciosApp app)
    {
        _app = app;
        var titulo = new Label { Text = "Inventario — movimientos de stock", Dock = DockStyle.Top, Height = 46, Font = new Font("Segoe UI", 16, FontStyle.Bold), ForeColor = Color.FromArgb(30, 64, 110), Padding = new Padding(8, 6, 0, 0) };
        var filas = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 90, Padding = new Padding(10, 4, 10, 4), BackColor = Color.White };
        filas.Controls.AddRange(new Control[]
        {
            Etiqueta("Producto"), _producto, Etiqueta("Tipo"), _tipo,
            Etiqueta("Cantidad"), _cantidad, Etiqueta("Motivo"), _motivo,
            Etiqueta("Documento"), _documento, Boton("Registrar", Registrar)
        });
        _tipo.DataSource = Enum.GetValues<TipoMovimientoStock>();

        var panel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 6, 10, 10) };
        panel.Controls.Add(_grilla);
        Controls.Add(panel);
        Controls.Add(filas);
        Controls.Add(titulo);
        CargarProductos();
        Refrescar();
    }

    private static Label Etiqueta(string texto) => new() { Text = texto, AutoSize = true, Padding = new Padding(2, 10, 4, 0), Font = new Font("Segoe UI", 9) };

    private static Button Boton(string texto, EventHandler accion)
    {
        var b = new Button { Text = texto, Width = 110, Height = 30, Margin = new Padding(8, 6, 0, 0), FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(35, 90, 160), ForeColor = Color.White };
        b.FlatAppearance.BorderSize = 0;
        b.Click += accion;
        return b;
    }

    private void CargarProductos()
    {
        var productos = _app.Productos.Listar().Where(p => p.Activo).ToList();
        _producto.DataSource = productos;
        _producto.DisplayMember = nameof(Producto.Nombre);
        _producto.ValueMember = nameof(Producto.Id);
    }

    private void Registrar(object? sender, EventArgs e)
    {
        if (_producto.SelectedValue == null)
        {
            MessageBox.Show("Seleccione un producto.", "Inventario", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var resultado = _app.Inventario.Registrar(
            (int)_producto.SelectedValue, (TipoMovimientoStock)_tipo.SelectedItem!, _cantidad.Value,
            _motivo.Text, _documento.Text);
        if (!resultado)
        {
            MessageBox.Show(resultado.Error, "No se pudo registrar", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        _motivo.Clear();
        _documento.Clear();
        Refrescar();
    }

    private void Refrescar()
    {
        _grilla.DataSource = null;
        _grilla.DataSource = _app.Inventario.ListarMovimientos()
            .Select(m => new { m.Fecha, Producto = _app.Productos.Obtener(m.ProductoId)?.Nombre ?? "—", Tipo = m.Tipo.ToString(), m.Cantidad, m.StockAnterior, m.StockPosterior, m.Motivo, m.Documento })
            .ToList();
    }
}
