using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using GestionPymes.Domain.Entities;

namespace GestionPymes.UI;

public sealed class CompraEditor : Form
{
    private readonly ServiciosApp _app;
    private readonly ComboBox _proveedor = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 280 };
    private readonly DateTimePicker _fecha = new() { Format = DateTimePickerFormat.Short, Width = 130 };
    private readonly TextBox _observaciones = new() { Width = 380 };
    private readonly ComboBox _producto = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 280 };
    private readonly NumericUpDown _cantidad = new() { DecimalPlaces = 2, Minimum = 0.01m, Maximum = 1_000_000m, Width = 100 };
    private readonly NumericUpDown _precio = new() { DecimalPlaces = 2, Minimum = 0, Maximum = 1_000_000_000m, Width = 120 };
    private readonly DataGridView _items = new() { ReadOnly = true, AutoGenerateColumns = false, AllowUserToAddRows = false, Dock = DockStyle.Fill, BackgroundColor = Color.White, BorderStyle = BorderStyle.None };
    private readonly Label _totales = new() { Font = new Font("Segoe UI", 11, FontStyle.Bold), Dock = DockStyle.Bottom, Height = 34, Padding = new Padding(8, 8, 0, 0) };
    private readonly List<CompraItem> _lineas = new();

    public CompraEditor(ServiciosApp app)
    {
        _app = app;
        Text = "Nueva compra";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(860, 620);

        var cabecera = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 84, Padding = new Padding(12, 8, 12, 2), BackColor = Color.FromArgb(246, 248, 251) };
        cabecera.Controls.AddRange(new Control[]
        {
            Etiqueta("Proveedor"), _proveedor, Etiqueta("Fecha"), _fecha, Etiqueta("Observaciones"), _observaciones
        });
        var proveedores = _app.Proveedores.Listar().Where(p => p.Activo).ToList();
        _proveedor.DataSource = proveedores;
        _proveedor.DisplayMember = nameof(Proveedor.RazonSocial);
        _proveedor.ValueMember = nameof(Proveedor.Id);

        var entrada = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 60, Padding = new Padding(12, 4, 12, 2), BackColor = Color.White };
        entrada.Controls.AddRange(new Control[]
        {
            Etiqueta("Producto"), _producto, Etiqueta("Cant."), _cantidad, Etiqueta("Precio compra"), _precio,
            Boton("Agregar", Agregar, true), Boton("Quitar", Quitar, false)
        });
        var productos = _app.Productos.Listar().Where(p => p.Activo).ToList();
        _producto.DataSource = productos;
        _producto.DisplayMember = nameof(Producto.Nombre);
        _producto.ValueMember = nameof(Producto.Id);
        _producto.SelectedIndexChanged += (_, _) =>
        {
            if (_producto.SelectedItem is Producto p) _precio.Value = Math.Min(p.PrecioCompra, _precio.Maximum);
        };
        if (productos.Count > 0 && _producto.SelectedItem is Producto primero)
            _precio.Value = Math.Min(primero.PrecioCompra, _precio.Maximum);

        foreach (var (nombre, ancho) in new[] { ("Código", 120), ("Descripción", 230), ("Cantidad", 100), ("Precio", 120), ("Subtotal", 130) })
            _items.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = nombre, Width = ancho });
        EstiloGrilla.Aplicar(_items);
        var totalPanel = new Panel { Dock = DockStyle.Bottom, Height = 52, Padding = new Padding(12) };
        totalPanel.Controls.Add(_totales);
        var botones = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 56, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(12) };
        botones.Controls.Add(Boton("Cancelar", (_, _) => DialogResult = DialogResult.Cancel, false));
        botones.Controls.Add(Boton("Guardar compra", (_, _) => Guardar(), true));

        var centro = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 4, 12, 4) };
        centro.Controls.Add(_items);
        Controls.Add(centro);
        Controls.Add(botones);
        Controls.Add(totalPanel);
        Controls.Add(entrada);
        Controls.Add(cabecera);
        Actualizar();
    }

    private static Label Etiqueta(string texto) => new() { Text = texto, AutoSize = true, Padding = new Padding(2, 10, 4, 0), Font = new Font("Segoe UI", 9) };

    private static Button Boton(string texto, EventHandler accion, bool principal)
    {
        var b = new Button { Text = texto, Width = Math.Max(90, texto.Length * 8), Height = 30, Margin = new Padding(6, 4, 0, 0), FlatStyle = FlatStyle.Flat, BackColor = principal ? Color.FromArgb(35, 90, 160) : Color.White, ForeColor = principal ? Color.White : Color.FromArgb(50, 60, 75) };
        b.FlatAppearance.BorderSize = principal ? 0 : 1;
        b.FlatAppearance.BorderColor = Color.FromArgb(200, 210, 225);
        b.Click += accion;
        return b;
    }

    private void Agregar(object? sender, EventArgs e)
    {
        if (_producto.SelectedItem is not Producto producto) return;
        _lineas.Add(new CompraItem
        {
            ProductoId = producto.Id, Codigo = producto.Codigo, Descripcion = producto.Nombre,
            Cantidad = _cantidad.Value, PrecioUnitario = _precio.Value,
            Subtotal = Math.Round(_cantidad.Value * _precio.Value, 2, MidpointRounding.AwayFromZero)
        });
        Actualizar();
    }

    private void Quitar(object? sender, EventArgs e)
    {
        if (_items.CurrentRow == null) return;
        _lineas.RemoveAt(_items.CurrentRow.Index);
        Actualizar();
    }

    private void Actualizar()
    {
        _items.Rows.Clear();
        foreach (var i in _lineas)
            _items.Rows.Add(i.Codigo, i.Descripcion, i.Cantidad.ToString("N2", CultureInfo.InvariantCulture),
                i.PrecioUnitario.ToString("N2", CultureInfo.InvariantCulture), i.Subtotal.ToString("N2", CultureInfo.InvariantCulture));
        decimal subtotal = _lineas.Sum(i => i.Subtotal);
        decimal iva = _lineas.Sum(i => i.Subtotal * (_app.Productos.Obtener(i.ProductoId)?.AlicuotaIva ?? 21m) / 100m);
        _totales.Text = $"Subtotal: {subtotal:N2}    IVA estimado: {iva:N2}    TOTAL: {subtotal + iva:N2}";
    }

    private void Guardar()
    {
        if (_proveedor.SelectedValue == null)
        {
            MessageBox.Show("Seleccione un proveedor.", "Compra", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var compra = new Compra
        {
            ProveedorId = (int)_proveedor.SelectedValue,
            ProveedorNombre = _proveedor.Text,
            Fecha = _fecha.Value,
            Observaciones = _observaciones.Text
        };
        foreach (var linea in _lineas) compra.Items.Add(linea);
        var resultado = _app.Compras.Crear(compra, _proveedor.Text);
        if (!resultado)
        {
            MessageBox.Show(resultado.Error, "No se pudo guardar", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        DialogResult = DialogResult.OK;
    }
}
