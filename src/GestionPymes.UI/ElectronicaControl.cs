using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using GestionPymes.Application.Abstractions;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;

namespace GestionPymes.UI;

public sealed class ElectronicaControl : UserControl
{
    private readonly ServiciosApp _app;
    private readonly DataGridView _grilla = new()
    {
        ReadOnly = true, AutoGenerateColumns = true, AllowUserToAddRows = false,
        Dock = DockStyle.Fill, BackgroundColor = Color.White, BorderStyle = BorderStyle.None,
        SelectionMode = DataGridViewSelectionMode.FullRowSelect
    };
    private readonly Dictionary<int, ComprobanteElectronico> _comprobantes = new();
    private readonly TextBox _idFactura = new() { Width = 110, PlaceholderText = "Id de factura" };
    private readonly NumericUpDown _importe = new()
    {
        DecimalPlaces = 2, Minimum = 0.01m, Maximum = 1_000_000_000m, Width = 110, ThousandsSeparator = true
    };
    private readonly TextBox _motivo = new() { Width = 170, PlaceholderText = "Motivo" };
    private readonly Label _advertencia = new()
    {
        Text = "Modo simulado: el CAE no es válido ante AFIP",
        Dock = DockStyle.Top, Height = 30, TextAlign = ContentAlignment.MiddleLeft,
        Padding = new Padding(12, 0, 0, 0), Font = new Font("Segoe UI", 9, FontStyle.Bold),
        BackColor = Color.FromArgb(255, 243, 205), ForeColor = Color.FromArgb(140, 90, 0),
        Visible = false
    };

    public ElectronicaControl(ServiciosApp app)
    {
        _app = app;
        var titulo = new Label
        {
            Text = "Facturación electrónica", Dock = DockStyle.Top, Height = 46,
            Font = new Font("Segoe UI", 16, FontStyle.Bold), ForeColor = Color.FromArgb(30, 64, 110),
            Padding = new Padding(8, 6, 0, 0)
        };
        var acciones = new FlowLayoutPanel
        {
            Dock = DockStyle.Top, Height = 58, Padding = new Padding(10, 6, 10, 2),
            BackColor = Color.White, WrapContents = false, AutoScroll = true
        };
        acciones.Controls.AddRange(new Control[]
        {
            Etiqueta("Id factura"), _idFactura, Etiqueta("Importe"), _importe, Etiqueta("Motivo"), _motivo,
            Boton("Emitir factura", (_, _) => EmitirFactura(), true),
            Boton("Emitir nota de crédito", (_, _) => EmitirNota(TipoComprobanteFE.NotaCredito), false),
            Boton("Emitir nota de débito", (_, _) => EmitirNota(TipoComprobanteFE.NotaDebito), false),
            Boton("Ver QR", (_, _) => VerQr(), false)
        });

        var panel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 6, 10, 10) };
        panel.Controls.Add(_grilla);
        Controls.Add(panel);
        Controls.Add(acciones);
        Controls.Add(_advertencia);
        Controls.Add(titulo);
        EstiloGrilla.Aplicar(_grilla);

        _advertencia.Visible = _app.Configuracion.Obtener().ElectronicoModoSimulado;
        Refrescar();
    }

    private static Label Etiqueta(string texto) => new()
    {
        Text = texto, AutoSize = true, Padding = new Padding(2, 10, 4, 0), Font = new Font("Segoe UI", 9)
    };

    private static Button Boton(string texto, EventHandler accion, bool principal)
    {
        var b = new Button { Text = texto, Width = texto.Length > 15 ? 150 : 110, Height = 30, Margin = new Padding(8, 2, 0, 0) };
        Estilo(b, principal);
        b.Click += accion;
        return b;
    }

    private static void Estilo(Button b, bool principal)
    {
        b.Width = Math.Max(b.Width, principal ? 110 : 120);
        b.Height = 30;
        b.Margin = new Padding(8, 2, 0, 0);
        b.FlatStyle = FlatStyle.Flat;
        b.FlatAppearance.BorderSize = 0;
        b.BackColor = principal ? Color.FromArgb(35, 90, 160) : Color.White;
        b.ForeColor = principal ? Color.White : Color.FromArgb(50, 60, 75);
        if (!principal) b.FlatAppearance.BorderColor = Color.FromArgb(200, 210, 225);
    }

    private ComprobanteElectronico? Seleccionado()
    {
        if (_grilla.CurrentRow?.Cells["Id"]?.Value is not int id) return null;
        return _comprobantes.TryGetValue(id, out var comprobante) ? comprobante : null;
    }

    private void Refrescar()
    {
        _comprobantes.Clear();
        var comprobantes = _app.Electronica.Listar()
            .OrderByDescending(c => c.Fecha).ThenByDescending(c => c.Id).ToList();
        foreach (var comprobante in comprobantes) _comprobantes[comprobante.Id] = comprobante;

        _grilla.DataSource = null;
        _grilla.DataSource = comprobantes.Select(c => new
        {
            c.Id,
            Tipo = c.Tipo.ToString(),
            Letra = c.Letra.ToString(),
            Numero = c.Numero.ToString(CultureInfo.InvariantCulture),
            c.Fecha,
            RazonSocial = string.IsNullOrWhiteSpace(c.RazonSocialCliente) ? "—" : c.RazonSocialCliente,
            c.Importe,
            CAE = string.IsNullOrWhiteSpace(c.CAE) ? "—" : c.CAE,
            Estado = c.Estado.ToString()
        }).ToList();
        if (_grilla.Columns["Id"] is { } columna) columna.Visible = false;
    }

    private void EmitirFactura()
    {
        if (!IdFactura(out int id)) return;
        var resultado = _app.Electronica.EmitirFactura(id);
        Resultado(resultado, "Factura emitida.");
    }

    private void EmitirNota(TipoComprobanteFE tipo)
    {
        if (!IdFactura(out int id)) return;
        if (string.IsNullOrWhiteSpace(_motivo.Text))
        {
            MessageBox.Show("Ingrese el motivo de la nota.", "Facturación electrónica",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        var resultado = _app.Electronica.EmitirNota(id, tipo, _importe.Value, _motivo.Text.Trim());
        Resultado(resultado, tipo == TipoComprobanteFE.NotaCredito
            ? "Nota de crédito emitida." : "Nota de débito emitida.");
    }

    private bool IdFactura(out int id)
    {
        id = 0;
        if (int.TryParse(_idFactura.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out id) && id > 0)
            return true;
        MessageBox.Show("Ingrese un Id de factura válido.", "Facturación electrónica",
            MessageBoxButtons.OK, MessageBoxIcon.Warning);
        return false;
    }

    private void VerQr()
    {
        var comprobante = Seleccionado();
        if (comprobante == null)
        {
            MessageBox.Show("Seleccione un comprobante.", "Facturación electrónica",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (string.IsNullOrWhiteSpace(comprobante.QR))
        {
            MessageBox.Show("El comprobante seleccionado no tiene QR.", "Facturación electrónica",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        try
        {
            Clipboard.SetText(comprobante.QR);
            MessageBox.Show("QR copiado al portapapeles.", "Facturación electrónica",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show("No se pudo copiar el QR: " + ex.Message, "Facturación electrónica",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void Resultado(Result resultado, string mensaje)
    {
        MessageBox.Show(resultado ? mensaje : resultado.Error, "Facturación electrónica",
            MessageBoxButtons.OK, resultado ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        Refrescar();
    }
}
