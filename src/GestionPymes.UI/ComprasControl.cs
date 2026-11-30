using System.Drawing;
using System.Windows.Forms;
using GestionPymes.Domain;

namespace GestionPymes.UI;

public sealed class ComprasControl : UserControl
{
    private readonly ServiciosApp _app;
    private readonly DateTimePicker _desde = new() { Format = DateTimePickerFormat.Short, Width = 120 };
    private readonly DateTimePicker _hasta = new() { Format = DateTimePickerFormat.Short, Width = 120 };
    private readonly TextBox _filtro = new() { Width = 180, PlaceholderText = "Número o proveedor" };
    private readonly DataGridView _grilla = new() { ReadOnly = true, AutoGenerateColumns = true, AllowUserToAddRows = false, Dock = DockStyle.Fill, BackgroundColor = Color.White, BorderStyle = BorderStyle.None, SelectionMode = DataGridViewSelectionMode.FullRowSelect };
    private readonly Button _pagar = new() { Text = "Marcar pagada" };
    private readonly Button _anular = new() { Text = "Anular" };
    private readonly CheckBox _retGanancias = new() { Text = "Ret. Ganancias", AutoSize = true };
    private readonly NumericUpDown _porcGanancias = new() { DecimalPlaces = 2, Minimum = 0, Maximum = 100m, Width = 60, Value = 6m };
    private readonly CheckBox _retIva = new() { Text = "Ret. IVA", AutoSize = true };
    private readonly NumericUpDown _porcIva = new() { DecimalPlaces = 2, Minimum = 0, Maximum = 100m, Width = 60, Value = 3m };
    private readonly CheckBox _retIibb = new() { Text = "Ret. IIBB", AutoSize = true };
    private readonly NumericUpDown _porcIibb = new() { DecimalPlaces = 2, Minimum = 0, Maximum = 100m, Width = 60, Value = 3.5m };
    private readonly Button _pagarConRetenciones = new() { Text = "Pagar con retenciones", Width = 170 };
    private Dictionary<int, Domain.Entities.Compra> _porId = new();

    public ComprasControl(ServiciosApp app)
    {
        _app = app;
        var titulo = new Label { Text = "Compras", Dock = DockStyle.Top, Height = 46, Font = new Font("Segoe UI", 16, FontStyle.Bold), ForeColor = Color.FromArgb(30, 64, 110), Padding = new Padding(8, 6, 0, 0) };
        _desde.Value = new DateTime(_app.Reloj.Hoy.Year, 1, 1);
        var acciones = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 86, Padding = new Padding(10, 6, 10, 2), BackColor = Color.White, AutoScroll = true };
        acciones.Controls.AddRange(new Control[]
        {
            Etiqueta("Desde"), _desde, Etiqueta("Hasta"), _hasta, _filtro,
            Boton("Buscar", (_, _) => Refrescar(), false),
            Boton("Nueva compra", (_, _) => Nueva(), true), _pagar, _anular,
            Etiqueta("Retenciones"), _retGanancias, _porcGanancias,
            _retIva, _porcIva, _retIibb, _porcIibb, _pagarConRetenciones
        });
        Estilo(_pagar, true);
        Estilo(_anular, false);
        Estilo(_pagarConRetenciones, false);
        _pagar.Click += (_, _) => Accion(true);
        _anular.Click += (_, _) => Accion(false);
        _pagarConRetenciones.Click += (_, _) => PagarConRetenciones();

        var panel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 6, 10, 10) };
        panel.Controls.Add(_grilla);
        Controls.Add(panel);
        Controls.Add(acciones);
        Controls.Add(titulo);
        EstiloGrilla.Aplicar(_grilla);
        Refrescar();
    }

    private static Label Etiqueta(string texto) => new() { Text = texto, AutoSize = true, Padding = new Padding(2, 10, 4, 0), Font = new Font("Segoe UI", 9) };

    private static Button Boton(string texto, EventHandler accion, bool principal)
    {
        var b = new Button { Text = texto, Width = 120, Height = 30, Margin = new Padding(8, 2, 0, 0) };
        Estilo(b, principal);
        b.Click += accion;
        return b;
    }

    private static void Estilo(Button b, bool principal)
    {
        b.FlatStyle = FlatStyle.Flat;
        b.FlatAppearance.BorderSize = principal ? 0 : 1;
        b.FlatAppearance.BorderColor = Color.FromArgb(200, 210, 225);
        b.BackColor = principal ? Color.FromArgb(35, 90, 160) : Color.White;
        b.ForeColor = principal ? Color.White : Color.FromArgb(50, 60, 75);
    }

    private void Refrescar()
    {
        var entidad = _app.Compras.Listar(_desde.Value, _hasta.Value, _filtro.Text);
        _porId = entidad.ToDictionary(c => c.Id);
        _grilla.DataSource = null;
        _grilla.DataSource = entidad.Select(c => new
        {
            c.Id, c.Numero, c.Fecha, Proveedor = c.ProveedorNombre, c.Subtotal, c.TotalIva, c.Total,
            Estado = c.Estado.ToString()
        }).ToList();
    }

    private void Nueva()
    {
        using var editor = new CompraEditor(_app);
        if (editor.ShowDialog() == DialogResult.OK) Refrescar();
    }

    private void Accion(bool pagar)
    {
        var compra = CompraSeleccionada();
        if (compra == null) return;
        var resultado = pagar ? _app.Compras.MarcarPagada(compra.Id) : _app.Compras.Anular(compra.Id);
        MessageBox.Show(resultado ? (pagar ? "Compra pagada." : "Compra anulada.") : resultado.Error, "Compras",
            MessageBoxButtons.OK, resultado ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        Refrescar();
    }

    private void PagarConRetenciones()
    {
        var compra = CompraSeleccionada();
        if (compra == null) return;
        var retenciones = new List<SolicitudRetencion>();
        if (_retGanancias.Checked) retenciones.Add(new(ConceptoRetencion.Ganancias, _porcGanancias.Value));
        if (_retIva.Checked) retenciones.Add(new(ConceptoRetencion.Iva, _porcIva.Value));
        if (_retIibb.Checked) retenciones.Add(new(ConceptoRetencion.Iibb, _porcIibb.Value));
        if (retenciones.Count == 0)
        {
            MessageBox.Show("Marque al menos un concepto de retención.", "Compras",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var resultado = _app.Compras.Pagar(compra.Id, retenciones);
        MessageBox.Show(resultado ? "Compra pagada con retenciones." : resultado.Error, "Compras",
            MessageBoxButtons.OK, resultado ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        Refrescar();
    }

    private Domain.Entities.Compra? CompraSeleccionada()
    {
        if (_grilla.CurrentRow?.Cells["Id"].Value is not int id || !_porId.TryGetValue(id, out var compra))
        {
            MessageBox.Show("Seleccione una compra.", "Compras", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return null;
        }
        return compra;
    }
}
