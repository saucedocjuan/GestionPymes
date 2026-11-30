using System.Drawing;
using System.Windows.Forms;
using GestionPymes.Application.Abstractions;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;
using GestionPymes.UI.Impresion;

namespace GestionPymes.UI;

public sealed class DocumentosControl : UserControl
{
    private readonly ServiciosApp _app;
    private readonly ComboBox _tipo = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
    private readonly TextBox _filtro = new() { Width = 200, PlaceholderText = "Número o cliente" };
    private readonly DataGridView _grilla = new() { ReadOnly = true, AutoGenerateColumns = true, AllowUserToAddRows = false, Dock = DockStyle.Fill, BackgroundColor = Color.White, BorderStyle = BorderStyle.None, SelectionMode = DataGridViewSelectionMode.FullRowSelect };
    private readonly Dictionary<int, DocumentoComercial> _porId = new();

    public DocumentosControl(ServiciosApp app)
    {
        _app = app;
        var titulo = new Label { Text = "Documentos de venta", Dock = DockStyle.Top, Height = 46, Font = new Font("Segoe UI", 16, FontStyle.Bold), ForeColor = Color.FromArgb(30, 64, 110), Padding = new Padding(8, 6, 0, 0) };
        var acciones = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 54, Padding = new Padding(10, 6, 10, 2), BackColor = Color.White };
        var botones = new[]
        {
            Boton("Buscar", (_, _) => Refrescar(), false),
            Boton("Nuevo documento", (_, _) => Nuevo(), true),
            Boton("Aceptar presupuesto", (_, _) => Aceptar(), false),
            Boton("Facturar pedido", (_, _) => Facturar(), false),
            Boton("Generar remito", (_, _) => Remitir(), false),
            Boton("Rechazar", (_, _) => Cambiar(d => _app.Documentos.Rechazar(d.Id), "Documento rechazado."), false),
            Boton("Anular", (_, _) => Cambiar(d => _app.Documentos.Anular(d.Id), "Documento anulado."), false),
            Boton("Guardar PDF", (_, _) => GuardarPdf(), false)
        };
        _tipo.Items.Add("Todos");
        _tipo.Items.AddRange(Enum.GetNames<TipoDocumento>());
        _tipo.SelectedIndex = 0;
        _tipo.SelectedIndexChanged += (_, _) => Refrescar();
        acciones.Controls.AddRange(new Control[] { Etiqueta("Tipo"), _tipo, _filtro }.Concat(botones).ToArray());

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
        var b = new Button { Text = texto, Width = Math.Max(110, texto.Length * 8), Height = 30, Margin = new Padding(8, 2, 0, 0), FlatStyle = FlatStyle.Flat, BackColor = principal ? Color.FromArgb(35, 90, 160) : Color.White, ForeColor = principal ? Color.White : Color.FromArgb(50, 60, 75), FlatAppearance = { BorderSize = principal ? 0 : 1, BorderColor = Color.FromArgb(200, 210, 225) } };
        b.Click += accion;
        return b;
    }

    private TipoDocumento? TipoSeleccionado => _tipo.SelectedIndex > 0
        ? Enum.Parse<TipoDocumento>(_tipo.SelectedItem!.ToString()!) : null;

    private DocumentoComercial? Seleccionada()
    {
        if (_grilla.CurrentRow?.Cells["Id"]?.Value is not int id) return null;
        return _porId.TryGetValue(id, out var documento) ? documento : null;
    }

    private void Refrescar()
    {
        var documentos = _app.Documentos.Listar(TipoSeleccionado, _filtro.Text);
        _grilla.DataSource = null;
        _grilla.DataSource = documentos.Select(d => new
        {
            d.Id, Tipo = d.Tipo.ToString(), d.Numero, d.Fecha, Cliente = d.ClienteNombre,
            d.Subtotal, d.TotalIva, d.Total, Estado = d.Estado.ToString(), d.CondicionPago,
            Origen = d.OrigenId, Factura = d.FacturaId
        }).ToList();
        _porId.Clear();
        foreach (var documento in documentos) _porId[documento.Id] = documento;
    }

    private void Nuevo()
    {
        using var editor = new DocumentoEditor(_app);
        if (editor.ShowDialog() == DialogResult.OK) Refrescar();
    }

    private void Aceptar()
    {
        var documento = Seleccionada();
        if (documento == null) return;
        if (documento.Tipo != TipoDocumento.Presupuesto)
        {
            MessageBox.Show("Seleccione un presupuesto.", "Documentos", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var resultado = _app.Documentos.Aceptar(documento.Id);
        Mostrar(resultado, "Pedido generado desde el presupuesto.");
    }

    private void Facturar()
    {
        var documento = Seleccionada();
        if (documento == null) return;
        if (documento.Tipo != TipoDocumento.Pedido)
        {
            MessageBox.Show("Seleccione un pedido.", "Documentos", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var resultado = _app.Documentos.Facturar(documento.Id);
        Mostrar(resultado, "Pedido facturado.");
    }

    private void Remitir()
    {
        var documento = Seleccionada();
        if (documento == null) return;
        int? facturaId = documento.FacturaId;
        if (!facturaId.HasValue && documento.Tipo == TipoDocumento.Pedido)
        {
            var factura = _app.Facturas.Listar().FirstOrDefault(f =>
                f.Observaciones.StartsWith("Pedido " + documento.Numero, StringComparison.Ordinal));
            facturaId = factura?.Id;
        }
        if (!facturaId.HasValue)
        {
            MessageBox.Show("Facture el pedido antes de generar el remito.", "Documentos",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var resultado = _app.Documentos.GenerarRemito(facturaId.Value);
        Mostrar(resultado, "Remito generado.");
    }

    private void Cambiar(Func<DocumentoComercial, Application.Abstractions.Result> accion, string mensaje)
    {
        var documento = Seleccionada();
        if (documento == null) return;
        Mostrar(accion(documento), mensaje);
    }

    private void Mostrar(Result resultado, string mensaje)
    {
        MessageBox.Show(resultado ? mensaje : resultado.Error, "Documentos", MessageBoxButtons.OK,
            resultado ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        Refrescar();
    }

    private void Mostrar<T>(Result<T> resultado, string mensaje) =>
        Mostrar(resultado.Exito ? Result.Ok() : Result.Fallo(resultado.Error), mensaje);

    private void GuardarPdf()
    {
        var documento = Seleccionada();
        if (documento == null) return;
        using var dialogo = new SaveFileDialog { Filter = "PDF (*.pdf)|*.pdf", FileName = documento.Numero.Replace('-', '_') + ".pdf" };
        if (dialogo.ShowDialog() != DialogResult.OK) return;
        var lineas = new List<string>
        {
            $"{documento.Tipo} N°: {documento.Numero}    Fecha: {documento.Fecha:dd/MM/yyyy}",
            $"Cliente: {documento.ClienteNombre}",
            $"Condición de pago: {documento.CondicionPago}"
        };
        if (documento.Vencimiento.HasValue)
            lineas.Add($"Vencimiento: {documento.Vencimiento.Value:dd/MM/yyyy}");
        lineas.Add(string.Empty);
        foreach (var item in documento.Items)
            lineas.Add($"{item.Cantidad:N2} x {item.Descripcion}  {item.PrecioUnitario:N2} = {item.Subtotal:N2}");
        lineas.Add($"TOTAL: {documento.Total:N2}");
        lineas.Add($"Estado: {documento.Estado}");
        if (documento.FacturaId.HasValue) lineas.Add("Factura asociada N°: " + documento.FacturaId);
        PdfSimple.Guardar(dialogo.FileName, documento.Numero, lineas);
    }
}
