using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;

namespace GestionPymes.UI;

/// <summary>Alta de presupuestos y pedidos. Los remitos se generan desde una factura.</summary>
public sealed class DocumentoEditor : Form
{
    private readonly ServiciosApp _app;
    private readonly ComboBox _tipo = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
    private readonly ComboBox _cliente = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    private readonly DateTimePicker _fecha = new() { Format = DateTimePickerFormat.Short, Width = 120 };
    private readonly DateTimePicker _vencimiento = new() { Format = DateTimePickerFormat.Short, Width = 120, ShowCheckBox = true, Checked = false };
    private readonly ComboBox _condicionPago = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
    private readonly TextBox _formaPago = new() { Text = "Efectivo", Width = 120 };
    private readonly TextBox _observaciones = new() { Width = 320 };

    private readonly ComboBox _producto = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    private readonly NumericUpDown _cantidad = new() { DecimalPlaces = 2, Minimum = 0.01m, Maximum = 1_000_000m, Width = 90 };
    private readonly NumericUpDown _precio = new() { DecimalPlaces = 2, Minimum = 0, Maximum = 1_000_000_000m, Width = 110 };
    private readonly NumericUpDown _descuento = new() { DecimalPlaces = 2, Minimum = 0, Maximum = 1_000_000_000m, Width = 90 };
    private readonly NumericUpDown _iva = new() { DecimalPlaces = 2, Minimum = 0, Maximum = 100, Width = 70, Value = 21 };

    private readonly DataGridView _items = new() { ReadOnly = true, AutoGenerateColumns = false, AllowUserToAddRows = false, Dock = DockStyle.Fill, BackgroundColor = Color.White, BorderStyle = BorderStyle.None, SelectionMode = DataGridViewSelectionMode.FullRowSelect };
    private readonly Label _totales = new() { Font = new Font("Segoe UI", 11, FontStyle.Bold), Dock = DockStyle.Bottom, Height = 34, Padding = new Padding(8, 8, 0, 0) };
    private readonly List<DocumentoItem> _lineas = new();

    public DocumentoEditor(ServiciosApp app)
    {
        _app = app;
        Text = "Nuevo documento de venta";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(920, 680);
        MinimumSize = new Size(880, 620);

        var cabecera = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 120, Padding = new Padding(12, 8, 12, 2), BackColor = Color.FromArgb(246, 248, 251) };
        cabecera.Controls.AddRange(new Control[]
        {
            Etiqueta("Tipo"), _tipo, Etiqueta("Cliente"), _cliente, Etiqueta("Fecha"), _fecha,
            Etiqueta("Vencimiento"), _vencimiento, Etiqueta("Condición"), _condicionPago,
            Etiqueta("Forma de pago"), _formaPago, Etiqueta("Observaciones"), _observaciones
        });
        _tipo.DataSource = new[] { TipoDocumento.Presupuesto, TipoDocumento.Pedido };
        var clientes = _app.Clientes.Listar().Where(c => c.Activo).ToList();
        _cliente.DataSource = clientes;
        _cliente.DisplayMember = nameof(Cliente.RazonSocial);
        _cliente.ValueMember = nameof(Cliente.Id);
        _condicionPago.DataSource = CondicionesPago.Todas;
        _condicionPago.DisplayMember = nameof(CondicionPagoItem.Descripcion);
        _condicionPago.ValueMember = nameof(CondicionPagoItem.Codigo);
        _fecha.Value = _app.Reloj.Hoy;

        var entrada = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 62, Padding = new Padding(12, 4, 12, 2), BackColor = Color.White };
        entrada.Controls.AddRange(new Control[]
        {
            Etiqueta("Producto"), _producto, Etiqueta("Cant."), _cantidad,
            Etiqueta("Precio"), _precio, Etiqueta("Dto."), _descuento,
            Etiqueta("IVA %"), _iva, Boton("Agregar ítem", Agregar, true), Boton("Quitar ítem", Quitar, false)
        });
        var productos = _app.Productos.Listar().Where(p => p.Activo).ToList();
        _producto.DataSource = productos;
        _producto.DisplayMember = nameof(Producto.Nombre);
        _producto.ValueMember = nameof(Producto.Id);
        _producto.SelectedIndexChanged += (_, _) =>
        {
            if (_producto.SelectedItem is not Producto p) return;
            _precio.Value = Math.Min(p.PrecioVenta, _precio.Maximum);
            _iva.Value = Math.Min(p.AlicuotaIva, _iva.Maximum);
        };
        if (productos.Count > 0 && _producto.SelectedItem is Producto primero)
        {
            _precio.Value = Math.Min(primero.PrecioVenta, _precio.Maximum);
            _iva.Value = Math.Min(primero.AlicuotaIva, _iva.Maximum);
        }

        foreach (var (nombre, ancho) in new[] { ("Código", 120), ("Descripción", 220), ("Cantidad", 90), ("Precio", 100), ("Dto.", 90), ("IVA %", 70), ("Subtotal", 110) })
            _items.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = nombre, Width = ancho });
        EstiloGrilla.Aplicar(_items);
        var resultado = new Panel { Dock = DockStyle.Bottom, Height = 52, Padding = new Padding(12) };
        resultado.Controls.Add(_totales);
        var botones = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 56, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(12) };
        botones.Controls.Add(Boton("Cancelar", (_, _) => DialogResult = DialogResult.Cancel, false));
        botones.Controls.Add(Boton("Guardar documento", (_, _) => Guardar(), true));

        var centro = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 4, 12, 4) };
        centro.Controls.Add(_items);
        Controls.Add(centro);
        Controls.Add(botones);
        Controls.Add(resultado);
        Controls.Add(entrada);
        Controls.Add(cabecera);
        Actualizar();
    }

    private static Label Etiqueta(string texto) => new() { Text = texto, AutoSize = true, Padding = new Padding(2, 10, 4, 0), Font = new Font("Segoe UI", 9) };

    private static Button Boton(string texto, EventHandler accion, bool principal)
    {
        var b = new Button { Text = texto, Width = Math.Max(100, texto.Length * 8), Height = 30, Margin = new Padding(6, 4, 0, 0), FlatStyle = FlatStyle.Flat, BackColor = principal ? Color.FromArgb(35, 90, 160) : Color.White, ForeColor = principal ? Color.White : Color.FromArgb(50, 60, 75) };
        b.FlatAppearance.BorderSize = principal ? 0 : 1;
        b.FlatAppearance.BorderColor = Color.FromArgb(200, 210, 225);
        b.Click += accion;
        return b;
    }

    private void Agregar(object? sender, EventArgs e)
    {
        if (_producto.SelectedItem is not Producto producto)
        {
            MessageBox.Show("Seleccione un producto.", "Documentos", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var item = new DocumentoItem
        {
            ProductoId = producto.Id, Codigo = producto.Codigo, Descripcion = producto.Nombre,
            Cantidad = _cantidad.Value, PrecioUnitario = _precio.Value, Descuento = _descuento.Value,
            AlicuotaIva = _iva.Value,
            Subtotal = Math.Round(_cantidad.Value * _precio.Value - _descuento.Value, 2, MidpointRounding.AwayFromZero)
        };
        if (item.Subtotal < 0)
        {
            MessageBox.Show("El descuento no puede superar el importe del ítem.", "Documentos",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        _lineas.Add(item);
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
                i.PrecioUnitario.ToString("N2", CultureInfo.InvariantCulture),
                i.Descuento.ToString("N2", CultureInfo.InvariantCulture),
                i.AlicuotaIva.ToString("N2", CultureInfo.InvariantCulture),
                i.Subtotal.ToString("N2", CultureInfo.InvariantCulture));
        decimal subtotal = _lineas.Sum(i => i.Subtotal);
        decimal iva = _lineas.Sum(i => i.Subtotal * i.AlicuotaIva / 100m);
        _totales.Text = $"Subtotal: {subtotal:N2}    IVA: {iva:N2}    TOTAL: {subtotal + iva:N2}";
    }

    private void Guardar()
    {
        if (_cliente.SelectedValue == null)
        {
            MessageBox.Show("Seleccione un cliente.", "Documentos", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var documento = new DocumentoComercial
        {
            Tipo = (TipoDocumento)_tipo.SelectedItem!, ClienteId = (int)_cliente.SelectedValue,
            ClienteNombre = _cliente.Text, Fecha = _fecha.Value,
            Vencimiento = _vencimiento.Checked ? _vencimiento.Value : null,
            CondicionPago = _condicionPago.SelectedValue?.ToString() ?? "Contado",
            FormaPago = _formaPago.Text, Observaciones = _observaciones.Text
        };
        foreach (var linea in _lineas) documento.Items.Add(linea);

        var resultado = _app.Documentos.Crear(documento, _cliente.Text);
        if (!resultado)
        {
            MessageBox.Show(resultado.Error, "Documentos", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        DialogResult = DialogResult.OK;
    }
}
