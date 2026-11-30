using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using GestionPymes.Application.Servicios;
using GestionPymes.Domain.Entities;
using GestionPymes.UI.Impresion;

namespace GestionPymes.UI;

/// <summary>Venta rápida: el lector envía el código y Enter; se factura de contado y se imprime ticket.</summary>
public sealed class MostradorControl : UserControl
{
    private readonly ServiciosApp _app;
    private readonly TextBox _lector = new() { Width = 230, PlaceholderText = "Código de barras + Enter" };
    private readonly ComboBox _productos = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 260 };
    private readonly NumericUpDown _cantidad = new() { DecimalPlaces = 2, Minimum = 0.01m, Maximum = 1_000_000m, Width = 90 };
    private readonly DataGridView _grilla = new() { ReadOnly = true, AutoGenerateColumns = false, AllowUserToAddRows = false, Dock = DockStyle.Fill, BackgroundColor = Color.White, BorderStyle = BorderStyle.None, SelectionMode = DataGridViewSelectionMode.FullRowSelect };
    private readonly Label _totales = new() { Font = new Font("Segoe UI", 11, FontStyle.Bold), Dock = DockStyle.Bottom, Height = 34, Padding = new Padding(8, 8, 0, 0) };
    private readonly List<(Producto Producto, decimal Cantidad)> _carrito = new();

    public Factura? UltimaFactura { get; private set; }

    public MostradorControl(ServiciosApp app)
    {
        _app = app;
        var titulo = new Label { Text = "Mostrador — venta rápida", Dock = DockStyle.Top, Height = 46, Font = new Font("Segoe UI", 16, FontStyle.Bold), ForeColor = Color.FromArgb(30, 64, 110), Padding = new Padding(8, 6, 0, 0) };

        var lectorPanel = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 52, Padding = new Padding(10, 6, 10, 2), BackColor = Color.FromArgb(246, 248, 251) };
        lectorPanel.Controls.AddRange(new Control[]
        {
            Etiqueta("Lector"), _lector, Boton("Leer código", (_, _) => LeerCodigo(), false)
        });
        _lector.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                LeerCodigo();
                e.SuppressKeyPress = true;
            }
        };

        var entrada = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 56, Padding = new Padding(10, 4, 10, 2), BackColor = Color.White };
        var productos = _app.Productos.Listar().Where(p => p.Activo).ToList();
        _productos.DataSource = productos;
        _productos.DisplayMember = nameof(Producto.Nombre);
        _productos.ValueMember = nameof(Producto.Id);
        entrada.Controls.AddRange(new Control[]
        {
            Etiqueta("Producto"), _productos, Etiqueta("Cant."), _cantidad,
            Boton("Agregar", (_, _) => AgregarSeleccionado(), true),
            Boton("Quitar", (_, _) => Quitar(), false),
            Boton("Cobrar ticket", (_, _) => Cobrar(), true),
            Boton("Vista previa", (_, _) => VistaPrevia(), false),
            Boton("Guardar ticket PDF", (_, _) => GuardarPdf(), false)
        });

        foreach (var (nombre, ancho) in new[] { ("Código", 130), ("Descripción", 260), ("Cantidad", 100), ("Precio", 110), ("Subtotal", 120) })
            _grilla.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = nombre, Width = ancho });
        EstiloGrilla.Aplicar(_grilla);
        var centro = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 6, 10, 4) };
        centro.Controls.Add(_grilla);
        var pie = new Panel { Dock = DockStyle.Bottom, Height = 44 };
        pie.Controls.Add(_totales);

        Controls.Add(centro);
        Controls.Add(pie);
        Controls.Add(entrada);
        Controls.Add(lectorPanel);
        Controls.Add(titulo);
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

    private void LeerCodigo()
    {
        var producto = _app.Mostrador.BuscarPorCodigo(_lector.Text);
        if (producto == null)
        {
            MessageBox.Show("No hay un producto activo con ese código.", "Mostrador",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        _lector.Clear();
        Agregar(producto, 1m);
    }

    private void AgregarSeleccionado()
    {
        if (_productos.SelectedItem is not Producto producto)
        {
            MessageBox.Show("Seleccione un producto.", "Mostrador", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        Agregar(producto, _cantidad.Value);
    }

    private void Agregar(Producto producto, decimal cantidad)
    {
        if (_carrito.Any(i => i.Producto.Id == producto.Id))
        {
            int indice = _carrito.FindIndex(i => i.Producto.Id == producto.Id);
            var actual = _carrito[indice];
            _carrito[indice] = (actual.Producto, actual.Cantidad + cantidad);
        }
        else _carrito.Add((producto, cantidad));
        Actualizar();
    }

    private void Quitar()
    {
        if (_grilla.CurrentRow == null) return;
        _carrito.RemoveAt(_grilla.CurrentRow.Index);
        Actualizar();
    }

    private void Actualizar()
    {
        _grilla.Rows.Clear();
        foreach (var (producto, cantidad) in _carrito)
            _grilla.Rows.Add(producto.Codigo, producto.Nombre,
                cantidad.ToString("N2", CultureInfo.InvariantCulture),
                producto.PrecioVenta.ToString("N2", CultureInfo.InvariantCulture),
                (cantidad * producto.PrecioVenta).ToString("N2", CultureInfo.InvariantCulture));
        decimal total = _carrito.Sum(i => i.Cantidad * i.Producto.PrecioVenta * (1m + i.Producto.AlicuotaIva / 100m));
        _totales.Text = $"Ítems: {_carrito.Count}    TOTAL: {total:N2}";
    }

    private void Cobrar()
    {
        var items = _carrito.Select(i => new MostradorService.ItemVenta(i.Producto.Id, i.Cantidad)).ToList();
        var resultado = _app.Mostrador.Vender(items);
        if (!resultado)
        {
            MessageBox.Show(resultado.Error, "Mostrador", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        UltimaFactura = resultado.Valor;
        _carrito.Clear();
        Actualizar();
        MessageBox.Show("Ticket " + UltimaFactura!.Numero + " cobrado. Total: " + UltimaFactura.Total.ToString("C2"),
            "Mostrador", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void VistaPrevia()
    {
        if (UltimaFactura == null) return;
        ImpresorTicket.VistaPrevia(UltimaFactura, _app.Configuracion.Obtener());
    }

    private void GuardarPdf()
    {
        if (UltimaFactura == null) return;
        using var dialogo = new SaveFileDialog { Filter = "PDF (*.pdf)|*.pdf", FileName = "ticket-" + UltimaFactura.Numero.Replace('-', '_') + ".pdf" };
        if (dialogo.ShowDialog() != DialogResult.OK) return;
        ImpresorTicket.GuardarPdf(UltimaFactura, dialogo.FileName, _app.Configuracion.Obtener());
    }
}
