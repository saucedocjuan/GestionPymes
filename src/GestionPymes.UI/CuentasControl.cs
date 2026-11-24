using System.Drawing;
using System.Windows.Forms;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;

namespace GestionPymes.UI;

public sealed class CuentasControl : UserControl
{
    private readonly ServiciosApp _app;
    private readonly ComboBox _tipo = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
    private readonly ComboBox _entidad = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 250 };
    private readonly NumericUpDown _monto = new() { DecimalPlaces = 2, Minimum = 0.01m, Maximum = 1_000_000_000m, Width = 130 };
    private readonly TextBox _concepto = new() { Width = 240 };
    private readonly TextBox _formaPago = new() { Text = "Efectivo", Width = 140 };
    private readonly CheckBox _esCredito = new() { Text = "Es cobro / crédito", AutoSize = true };
    private readonly Label _saldo = new() { Font = new Font("Segoe UI", 13, FontStyle.Bold), ForeColor = Color.FromArgb(35, 90, 160), AutoSize = true, Padding = new Padding(6, 8, 0, 0) };
    private readonly DataGridView _grilla = new() { ReadOnly = true, AutoGenerateColumns = true, AllowUserToAddRows = false, Dock = DockStyle.Fill, BackgroundColor = Color.White, BorderStyle = BorderStyle.None };

    public CuentasControl(ServiciosApp app)
    {
        _app = app;
        var titulo = new Label { Text = "Cuentas corrientes", Dock = DockStyle.Top, Height = 46, Font = new Font("Segoe UI", 16, FontStyle.Bold), ForeColor = Color.FromArgb(30, 64, 110), Padding = new Padding(8, 6, 0, 0) };
        var filas = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 92, Padding = new Padding(10, 2, 10, 2), BackColor = Color.White };
        filas.Controls.AddRange(new Control[]
        {
            Etiqueta("Tipo"), _tipo, Etiqueta("Entidad"), _entidad, _saldo,
            Etiqueta("Monto"), _monto, Etiqueta("Concepto"), _concepto,
            Etiqueta("Forma de pago"), _formaPago, _esCredito, Boton("Registrar movimiento", Registrar)
        });
        _tipo.DataSource = Enum.GetValues<TipoCuenta>();
        _tipo.SelectedIndexChanged += (_, _) => CargarEntidades();
        _entidad.SelectedIndexChanged += (_, _) => Refrescar();

        var panel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 6, 10, 10) };
        panel.Controls.Add(_grilla);
        Controls.Add(panel);
        Controls.Add(filas);
        Controls.Add(titulo);
        CargarEntidades();
    }

    private static Label Etiqueta(string texto) => new() { Text = texto, AutoSize = true, Padding = new Padding(2, 10, 4, 0), Font = new Font("Segoe UI", 9) };

    private static Button Boton(string texto, EventHandler accion)
    {
        var b = new Button { Text = texto, Width = 150, Height = 30, Margin = new Padding(8, 6, 0, 0), FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(35, 90, 160), ForeColor = Color.White };
        b.FlatAppearance.BorderSize = 0;
        b.Click += accion;
        return b;
    }

    private TipoCuenta Tipo => _tipo.SelectedItem is TipoCuenta tipo ? tipo : TipoCuenta.Cliente;

    private void CargarEntidades()
    {
        var anterior = _entidad.SelectedValue as int?;
        _entidad.DataSource = Tipo == TipoCuenta.Cliente
            ? _app.Clientes.Listar().Select(c => new { c.Id, Nombre = c.RazonSocial }).ToList()
            : _app.Proveedores.Listar().Select(p => new { p.Id, Nombre = p.RazonSocial }).ToList();
        _entidad.DisplayMember = "Nombre";
        _entidad.ValueMember = "Id";
        if (anterior.HasValue && _entidad.Items.Count > 0) _entidad.SelectedValue = anterior.Value;
        Refrescar();
    }

    private void Registrar(object? sender, EventArgs e)
    {
        if (_entidad.SelectedValue == null)
        {
            MessageBox.Show("Seleccione un cliente o proveedor.", "Cuentas", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var resultado = _app.Cuentas.Registrar(Tipo, (int)_entidad.SelectedValue, _monto.Value,
            _concepto.Text, _formaPago.Text, _esCredito.Checked);
        if (!resultado)
        {
            MessageBox.Show(resultado.Error, "No se pudo registrar", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        _concepto.Clear();
        Refrescar();
    }

    private void Refrescar()
    {
        if (_entidad.SelectedValue is int id)
            _saldo.Text = "Saldo: " + _app.Cuentas.Saldo(Tipo, id).ToString("C2");
        else
            _saldo.Text = "Saldo: —";
        _grilla.DataSource = null;
        _grilla.DataSource = _app.Cuentas.Listar(Tipo, _entidad.SelectedValue as int?)
            .Select(m => new { m.Fecha, m.Concepto, m.Debito, m.Credito, m.Saldo, m.FormaPago, m.Comprobante })
            .ToList();
    }
}
