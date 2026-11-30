using System.Drawing;
using System.Windows.Forms;
using GestionPymes.Application.Servicios;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;
using GestionPymes.UI.Impresion;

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
    private readonly DataGridView _vencimientos = new() { ReadOnly = true, AutoGenerateColumns = true, AllowUserToAddRows = false, Dock = DockStyle.Fill, BackgroundColor = Color.White, BorderStyle = BorderStyle.None };
    private readonly DataGridView _antiguedad = new() { ReadOnly = true, AutoGenerateColumns = true, AllowUserToAddRows = false, Dock = DockStyle.Fill, BackgroundColor = Color.White, BorderStyle = BorderStyle.None };

    public ReciboDatos? UltimoRecibo { get; private set; }

    public CuentasControl(ServiciosApp app)
    {
        _app = app;
        var titulo = new Label { Text = "Cuentas corrientes", Dock = DockStyle.Top, Height = 46, Font = new Font("Segoe UI", 16, FontStyle.Bold), ForeColor = Color.FromArgb(30, 64, 110), Padding = new Padding(8, 6, 0, 0) };
        var filas = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 92, Padding = new Padding(10, 2, 10, 2), BackColor = Color.White };
        filas.Controls.AddRange(new Control[]
        {
            Etiqueta("Tipo"), _tipo, Etiqueta("Entidad"), _entidad, _saldo,
            Etiqueta("Monto"), _monto, Etiqueta("Concepto"), _concepto,
            Etiqueta("Forma de pago"), _formaPago, _esCredito, Boton("Registrar movimiento", Registrar),
            Boton("Cobro rápido", (_, _) => CobroPagoRapido(true)),
            Boton("Pago rápido", (_, _) => CobroPagoRapido(false)),
            Boton("Imprimir recibo", (_, _) => ImprimirReciboSeleccionado(null))
        });
        _tipo.DataSource = Enum.GetValues<TipoCuenta>();
        _tipo.SelectedIndexChanged += (_, _) => CargarEntidades();
        _entidad.SelectedIndexChanged += (_, _) => Refrescar();

        var split = new SplitContainer
        {
            Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterDistance = 260, BackColor = Color.White
        };
        split.Panel1.Controls.Add(PanelGrilla(_grilla, "Movimientos"));
        var inferior = new SplitContainer
        {
            Dock = DockStyle.Fill, Orientation = Orientation.Vertical, SplitterDistance = 520, BackColor = Color.White
        };
        inferior.Panel1.Controls.Add(PanelGrilla(_vencimientos, "Vencimientos y morosidad"));
        inferior.Panel2.Controls.Add(PanelGrilla(_antiguedad, "Antigüedad de deuda"));
        split.Panel2.Controls.Add(inferior);
        var panel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 6, 10, 10) };
        panel.Controls.Add(split);
        Controls.Add(panel);
        Controls.Add(filas);
        Controls.Add(titulo);
        EstiloGrilla.Aplicar(_grilla);
        EstiloGrilla.Aplicar(_vencimientos);
        EstiloGrilla.Aplicar(_antiguedad);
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

    private static Panel PanelGrilla(DataGridView grilla, string titulo)
    {
        var panel = new Panel { Dock = DockStyle.Fill };
        panel.Controls.Add(grilla);
        panel.Controls.Add(new Label
        {
            Text = titulo, Dock = DockStyle.Top, Height = 22, Font = new Font("Segoe UI", 9, FontStyle.Bold),
            ForeColor = Color.FromArgb(30, 64, 110), Padding = new Padding(4, 3, 0, 0)
        });
        return panel;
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

    private void CobroPagoRapido(bool cobro)
    {
        if (_entidad.SelectedValue is not int entidadId)
        {
            MessageBox.Show("Seleccione un cliente o proveedor.", "Cuentas", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var pendiente = _app.Cuentas.Vencimientos(Tipo)
            .Where(v => v.EntidadId == entidadId)
            .OrderBy(v => v.Vencimiento)
            .FirstOrDefault();
        if (pendiente == null)
        {
            MessageBox.Show("No hay comprobantes pendientes para la entidad.", "Cuentas",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (!Enum.TryParse<MedioPago>(_formaPago.Text, true, out var medio))
            medio = MedioPago.Efectivo;

        decimal aplicado = Math.Min(_monto.Value, pendiente.Pendiente);
        var resultado = cobro
            ? _app.Cuentas.RegistrarCobro(entidadId, aplicado, medio,
                "Cobro rápido " + pendiente.Comprobante, new[] { (pendiente.ComprobanteId, aplicado) })
            : _app.Cuentas.RegistrarPago(entidadId, aplicado, medio,
                "Pago rápido " + pendiente.Comprobante, new[] { (pendiente.ComprobanteId, aplicado) });
        if (!resultado)
        {
            MessageBox.Show(resultado.Error, "Cuentas", MessageBoxButtons.OK, MessageBoxIcon.Warning);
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
            .Select(m => new { m.Id, m.Fecha, m.Concepto, m.Debito, m.Credito, m.Saldo, m.FormaPago, m.Comprobante })
            .ToList();

        _vencimientos.DataSource = null;
        var vencimientos = _app.Cuentas.Vencimientos(Tipo);
        _vencimientos.DataSource = vencimientos
            .Where(v => !(_entidad.SelectedValue is int filtro) || v.EntidadId == filtro)
            .Select(v => new { v.EntidadNombre, v.Comprobante, v.Importe, v.Pendiente, v.Vencimiento, v.DiasAtraso })
            .ToList();

        _antiguedad.DataSource = null;
        _antiguedad.DataSource = _app.Cuentas.Antiguedad(Tipo)
            .Where(a => !(_entidad.SelectedValue is int filtro) || a.EntidadId == filtro)
            .Select(a => new
            {
                a.EntidadNombre, a.Corriente, a.Hasta30, a.Hasta60, a.Hasta90, a.Mas90, a.Total
            })
            .ToList();
    }

    /// <summary>
    /// Imprime el recibo del movimiento seleccionado. Con <paramref name="archivo"/>
    /// se guarda sin diálogo (útil para pruebas E2E); sin él se pide la ruta al usuario.
    /// </summary>
    public bool ImprimirReciboSeleccionado(string? archivo)
    {
        if (_grilla.CurrentRow?.Cells["Id"].Value is not int id)
        {
            MessageBox.Show("Seleccione un movimiento.", "Cuentas", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return false;
        }
        var resultado = _app.Cuentas.Recibo(id);
        if (!resultado)
        {
            MessageBox.Show(resultado.Error, "Cuentas", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
        if (archivo == null)
        {
            using var dialogo = new SaveFileDialog
            {
                Filter = "PDF (*.pdf)|*.pdf",
                FileName = "Recibo-" + resultado.Valor!.Comprobante + ".pdf"
            };
            if (dialogo.ShowDialog() != DialogResult.OK) return false;
            archivo = dialogo.FileName;
        }
        ImpresorRecibo.GuardarPdf(resultado.Valor!, archivo);
        UltimoRecibo = resultado.Valor;
        return true;
    }
}
