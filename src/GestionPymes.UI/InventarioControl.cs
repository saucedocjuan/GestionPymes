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
    private readonly ComboBox _deposito = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
    private readonly ComboBox _depositoDestino = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
    private readonly TextBox _codigoLote = new() { Width = 120 };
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

        var v3 = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 60, Padding = new Padding(10, 0, 10, 2), BackColor = Color.White };
        v3.Controls.AddRange(new Control[]
        {
            Etiqueta("Depósito"), _deposito, Etiqueta("Destino"), _depositoDestino,
            Etiqueta("Lote"), _codigoLote,
            Boton("Transferir", Transferir),
            Boton("Ingresar lote", IngresarLote),
            Boton("Ver stock por depósito", VerStock)
        });

        var panel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 6, 10, 10) };
        panel.Controls.Add(_grilla);
        Controls.Add(panel);
        Controls.Add(v3);
        Controls.Add(filas);
        Controls.Add(titulo);
        EstiloGrilla.Aplicar(_grilla);
        CargarProductos();
        CargarDepositos();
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

    private void CargarDepositos()
    {
        var depositos = _app.Inventario.Depositos().ToList();
        _deposito.DataSource = depositos.ToList();
        _deposito.DisplayMember = nameof(Deposito.Nombre);
        _deposito.ValueMember = nameof(Deposito.Id);
        _depositoDestino.DataSource = depositos.ToList();
        _depositoDestino.DisplayMember = nameof(Deposito.Nombre);
        _depositoDestino.ValueMember = nameof(Deposito.Id);
        if (depositos.Count > 1) _depositoDestino.SelectedIndex = 1;
    }

    private void Transferir(object? sender, EventArgs e)
    {
        if (!ProductoYDosDepositos(out int productoId, out int origen, out int destino)) return;
        var resultado = _app.Inventario.Transferir(productoId, origen, destino, _cantidad.Value,
            _motivo.Text.Length > 0 ? _motivo.Text : "Transferencia");
        if (!resultado)
        {
            MessageBox.Show(resultado.Error, "Inventario", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        Refrescar();
    }

    private void IngresarLote(object? sender, EventArgs e)
    {
        if (_producto.SelectedValue == null || _deposito.SelectedValue == null)
        {
            MessageBox.Show("Seleccione producto y depósito.", "Inventario", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var resultado = _app.Inventario.IngresarLote((int)_producto.SelectedValue,
            (int)_deposito.SelectedValue, _codigoLote.Text, _cantidad.Value,
            _app.Productos.Obtener((int)_producto.SelectedValue)?.PrecioCompra ?? 0m, null);
        if (!resultado)
        {
            MessageBox.Show(resultado.Error, "Inventario", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        _codigoLote.Clear();
        Refrescar();
    }

    private void VerStock(object? sender, EventArgs e)
    {
        if (_producto.SelectedValue == null) return;
        int productoId = (int)_producto.SelectedValue;
        var lineas = _app.Inventario.StockPorDeposito(productoId)
            .Select(s => $"{s.DepositoNombre}: {s.Cantidad:N2}");
        var lotes = _app.Inventario.Lotes(productoId).Select(l => l.Codigo);
        MessageBox.Show("Stock por depósito:\n" + string.Join("\n", lineas)
            + "\n\nLotes: " + string.Join(", ", lotes), "Inventario",
            MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private bool ProductoYDosDepositos(out int productoId, out int origen, out int destino)
    {
        productoId = _producto.SelectedValue is int p ? p : 0;
        origen = _deposito.SelectedValue is int o ? o : 0;
        destino = _depositoDestino.SelectedValue is int d ? d : 0;
        if (productoId == 0 || origen == 0 || destino == 0 || origen == destino)
        {
            MessageBox.Show("Seleccione un producto y dos depósitos distintos.", "Inventario",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return false;
        }
        return true;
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
