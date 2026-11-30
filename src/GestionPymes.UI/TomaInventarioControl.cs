using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using GestionPymes.Application.Servicios;
using GestionPymes.Domain.Entities;

namespace GestionPymes.UI;

/// <summary>Conteo físico por depósito: arma la lista y aplica los ajustes de una vez.</summary>
public sealed class TomaInventarioControl : UserControl
{
    private readonly ServiciosApp _app;
    private readonly ComboBox _deposito = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 190 };
    private readonly ComboBox _producto = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    private readonly NumericUpDown _conteo = new() { DecimalPlaces = 2, Minimum = 0, Maximum = 1_000_000m, Width = 110 };
    private readonly TextBox _documento = new() { Width = 170 };
    private readonly DataGridView _grilla = new() { ReadOnly = true, AutoGenerateColumns = false, AllowUserToAddRows = false, Dock = DockStyle.Fill, BackgroundColor = Color.White, BorderStyle = BorderStyle.None, SelectionMode = DataGridViewSelectionMode.FullRowSelect };
    private readonly List<(ConteoProducto Conteo, string Codigo, string Nombre, decimal Anterior)> _pendiente = new();

    public ResultadoToma? UltimaToma { get; private set; }

    public TomaInventarioControl(ServiciosApp app)
    {
        _app = app;
        var titulo = new Label { Text = "Inventario — toma física", Dock = DockStyle.Top, Height = 46, Font = new Font("Segoe UI", 16, FontStyle.Bold), ForeColor = Color.FromArgb(30, 64, 110), Padding = new Padding(8, 6, 0, 0) };

        var filas = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 100, Padding = new Padding(10, 6, 10, 2), BackColor = Color.White };
        _documento.Text = "INV-" + _app.Reloj.Hoy.ToString("yyyyMMdd");
        filas.Controls.AddRange(new Control[]
        {
            Etiqueta("Depósito"), _deposito, Etiqueta("Documento"), _documento,
            Etiqueta("Producto"), _producto, Etiqueta("Conteo"), _conteo,
            Boton("Agregar al conteo", Agregar, false),
            Boton("Quitar", Quitar, false),
            Boton("Aplicar toma", Aplicar, true)
        });
        foreach (var deposito in _app.Inventario.Depositos())
            _deposito.Items.Add(deposito);
        if (_deposito.Items.Count > 0) _deposito.SelectedIndex = 0;
        foreach (var producto in _app.Productos.Listar().Where(p => p.Activo))
            _producto.Items.Add(producto);
        if (_producto.Items.Count > 0) _producto.SelectedIndex = 0;

        foreach (var (nombre, ancho) in new[]
                 { ("Código", 140), ("Producto", 240), ("Stock depósito", 130), ("Conteo", 120), ("Diferencia", 120) })
            _grilla.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = nombre, Width = ancho });
        EstiloGrilla.Aplicar(_grilla);

        var central = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 6, 10, 10) };
        central.Controls.Add(_grilla);
        Controls.Add(central);
        Controls.Add(filas);
        Controls.Add(titulo);
        Refrescar();
    }

    private static Label Etiqueta(string texto) => new() { Text = texto, AutoSize = true, Padding = new Padding(2, 10, 4, 0), Font = new Font("Segoe UI", 9) };

    private static Button Boton(string texto, EventHandler accion, bool principal)
    {
        var b = new Button { Text = texto, Width = Math.Max(110, texto.Length * 8), Height = 30, Margin = new Padding(6, 4, 0, 0), FlatStyle = FlatStyle.Flat, BackColor = principal ? Color.FromArgb(35, 90, 160) : Color.White, ForeColor = principal ? Color.White : Color.FromArgb(50, 60, 75) };
        b.FlatAppearance.BorderSize = principal ? 0 : 1;
        b.FlatAppearance.BorderColor = Color.FromArgb(200, 210, 225);
        b.Click += accion;
        return b;
    }

    private int DepositoId => _deposito.SelectedItem is Deposito deposito ? deposito.Id : 0;

    private void Agregar(object? sender, EventArgs e)
    {
        if (_producto.SelectedItem is not Producto producto || DepositoId == 0)
        {
            MessageBox.Show("Seleccione un producto y un depósito.", "Inventario",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        decimal anterior = _app.Inventario.StockPorDeposito(producto.Id)
            .FirstOrDefault(s => s.DepositoId == DepositoId)?.Cantidad ?? 0m;
        var linea = (new ConteoProducto(producto.Id, _conteo.Value), producto.Codigo, producto.Nombre, anterior);
        int existente = _pendiente.FindIndex(p => p.Conteo.ProductoId == producto.Id);
        if (existente >= 0) _pendiente[existente] = linea;
        else _pendiente.Add(linea);
        _conteo.Value = 0m;
        Refrescar();
    }

    private void Quitar(object? sender, EventArgs e)
    {
        if (_grilla.CurrentRow == null) return;
        _pendiente.RemoveAt(_grilla.CurrentRow.Index);
        Refrescar();
    }

    private void Aplicar(object? sender, EventArgs e)
    {
        var resultado = _app.Inventario.TomarInventario(DepositoId,
            _pendiente.Select(p => p.Conteo).ToList(), _documento.Text);
        if (!resultado)
        {
            MessageBox.Show(resultado.Error, "Inventario", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        UltimaToma = resultado.Valor;
        _pendiente.Clear();
        Refrescar();
        MessageBox.Show("Toma " + UltimaToma!.Documento + " aplicada: " +
            UltimaToma.Ajustes.Count(a => a.Diferencia != 0) + " ajustes.",
            "Inventario", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void Refrescar()
    {
        _grilla.Rows.Clear();
        foreach (var (conteo, codigo, nombre, anterior) in _pendiente)
            _grilla.Rows.Add(codigo, nombre,
                anterior.ToString("N2", CultureInfo.InvariantCulture),
                conteo.Cantidad.ToString("N2", CultureInfo.InvariantCulture),
                (conteo.Cantidad - anterior).ToString("N2", CultureInfo.InvariantCulture));
    }
}
