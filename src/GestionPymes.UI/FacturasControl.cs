using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;
using GestionPymes.UI.Impresion;

namespace GestionPymes.UI;

public sealed class FacturasControl : UserControl
{
    private readonly ServiciosApp _app;
    private readonly DateTimePicker _desde = new() { Format = DateTimePickerFormat.Short, Width = 120 };
    private readonly DateTimePicker _hasta = new() { Format = DateTimePickerFormat.Short, Width = 120 };
    private readonly TextBox _filtro = new() { Width = 180, PlaceholderText = "Número o cliente" };
    private readonly DataGridView _grilla = new() { ReadOnly = true, AutoGenerateColumns = true, AllowUserToAddRows = false, Dock = DockStyle.Fill, BackgroundColor = Color.White, BorderStyle = BorderStyle.None, SelectionMode = DataGridViewSelectionMode.FullRowSelect };
    private readonly Button _cobrar = new() { Text = "Marcar pagada" };
    private readonly Button _anular = new() { Text = "Anular" };
    private readonly Button _imprimir = new() { Text = "Vista previa / Imprimir" };
    private readonly Button _pdf = new() { Text = "Guardar PDF" };

    public FacturasControl(ServiciosApp app)
    {
        _app = app;
        var titulo = new Label { Text = "Facturación", Dock = DockStyle.Top, Height = 46, Font = new Font("Segoe UI", 16, FontStyle.Bold), ForeColor = Color.FromArgb(30, 64, 110), Padding = new Padding(8, 6, 0, 0) };
        _desde.Value = new DateTime(_app.Reloj.Hoy.Year, 1, 1);
        var acciones = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 54, Padding = new Padding(10, 6, 10, 2), BackColor = Color.White };
        acciones.Controls.AddRange(new Control[]
        {
            Etiqueta("Desde"), _desde, Etiqueta("Hasta"), _hasta, _filtro,
            Boton("Buscar", (_, _) => Refrescar(), false),
            Boton("Nueva factura", (_, _) => Nueva(), true),
            _cobrar, _anular, _imprimir, _pdf
        });
        Estilo(_cobrar, true);
        Estilo(_anular, false);
        Estilo(_imprimir, false);
        Estilo(_pdf, false);
        _cobrar.Click += (_, _) => Accion("cobrar");
        _anular.Click += (_, _) => Accion("anular");
        _imprimir.Click += (_, _) =>
        {
            var factura = Seleccionada();
            if (factura == null) return;
            ImpresorFactura.VistaPrevia(factura, _app.Configuracion.Obtener(), ComprobanteDe(factura));
        };
        _pdf.Click += (_, _) => GuardarPdf();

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

    private Factura? Seleccionada() =>
        _grilla.CurrentRow?.DataBoundItem as Factura;

    private void Refrescar()
    {
        _grilla.DataSource = null;
        _grilla.DataSource = _app.Facturas.Listar(_desde.Value, _hasta.Value, _filtro.Text)
            .Select(f => new { f.Id, Letra = f.Letra.ToString(), f.Numero, f.Fecha, Cliente = f.ClienteNombre,
                f.Subtotal, f.TotalIva, f.Total, Estado = f.Estado.ToString(), f.FormaPago, f.CondicionPago }).ToList();
        // La fila visible es una proyección anónima; buscamos la entidad por Id.
        _gridIds = _app.Facturas.Listar(_desde.Value, _hasta.Value, _filtro.Text).ToDictionary(f => f.Id);
    }

    private Dictionary<int, Factura> _gridIds = new();

    private Factura? SeleccionadaPorId()
    {
        if (_grilla.CurrentRow?.Cells["Id"]?.Value is not int id) return null;
        return _gridIds.TryGetValue(id, out var factura) ? factura : null;
    }

    private ComprobanteElectronico? ComprobanteDe(Factura factura) => _app.Electronica.Listar()
        .Where(c => c.FacturaId == factura.Id && c.Tipo == TipoComprobanteFE.Factura
            && c.Estado != EstadoElectronico.Rechazado && !string.IsNullOrWhiteSpace(c.QR))
        .OrderByDescending(c => c.Id)
        .FirstOrDefault();

    private void Nueva()
    {
        using var editor = new FacturaEditor(_app);
        if (editor.ShowDialog() != DialogResult.OK) return;
        Refrescar();
    }

    private void GuardarPdf()
    {
        var factura = SeleccionadaPorId();
        if (factura == null) { MessageBox.Show("Seleccione una factura.", "Facturación", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
        using var dialogo = new SaveFileDialog
        {
            Filter = "PDF (*.pdf)|*.pdf",
            FileName = "factura-" + factura.Numero.Replace('-', '_') + ".pdf"
        };
        if (dialogo.ShowDialog() != DialogResult.OK) return;
        try
        {
            var comprobante = ComprobanteDe(factura);
            using var impresor = new ImpresorFactura(factura, _app.Configuracion.Obtener(), comprobante);
            PdfSimple.Guardar(dialogo.FileName, factura.Numero, impresor.Lineas,
                QrComprobante.Matriz(comprobante?.QR));
            if (MessageBox.Show("PDF generado. ¿Abrirlo?", "Facturación", MessageBoxButtons.YesNo,
                    MessageBoxIcon.Information) == DialogResult.Yes)
                Process.Start(new ProcessStartInfo(dialogo.FileName) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show("No se pudo generar el PDF: " + ex.Message, "Facturación",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void Accion(string cual)
    {
        var factura = SeleccionadaPorId();
        if (factura == null) { MessageBox.Show("Seleccione una factura.", "Facturación", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
        // AUD-09: el cobro pasa por CuentaService, con imputación y medio de pago,
        // en lugar del movimiento legacy sin AplicacionCuenta.
        if (cual == "cobrar")
        {
            decimal pendiente = _app.Cuentas.Pendiente(TipoCuenta.Cliente, factura.Id);
            if (pendiente <= 0m)
            {
                MessageBox.Show("La factura no tiene saldo pendiente.", "Facturación",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            Resultado(_app.Cuentas.RegistrarCobro(factura.ClienteId, pendiente, MedioPago.Efectivo,
                "Cobro de factura " + factura.Numero, new[] { (factura.Id, pendiente) }),
                "Factura cobrada.");
            return;
        }
        Resultado(_app.Facturas.Anular(factura.Id), "Factura anulada.");
    }

    private void Resultado(Application.Abstractions.Result resultado, string mensaje)
    {
        MessageBox.Show(resultado ? mensaje : resultado.Error, "Facturación",
            MessageBoxButtons.OK, resultado ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        Refrescar();
    }
}
