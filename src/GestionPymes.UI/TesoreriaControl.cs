using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using GestionPymes.Application.Abstractions;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;

namespace GestionPymes.UI;

public sealed class TesoreriaControl : UserControl
{
    private readonly ServiciosApp _app;
    private readonly DataGridView _grillaCajas = NuevaGrilla();
    private readonly DataGridView _grillaMovimientos = NuevaGrilla();
    private readonly DataGridView _grillaArqueos = NuevaGrilla();
    private readonly DataGridView _grillaBancos = NuevaGrilla();
    private readonly DataGridView _grillaTarjetas = NuevaGrilla();

    public TesoreriaControl(ServiciosApp app)
    {
        _app = app;
        var titulo = new Label
        {
            Text = "Tesorería", Dock = DockStyle.Top, Height = 46,
            Font = new Font("Segoe UI", 16, FontStyle.Bold), ForeColor = Color.FromArgb(30, 64, 110),
            Padding = new Padding(8, 6, 0, 0)
        };
        var acciones = new FlowLayoutPanel
        {
            Dock = DockStyle.Top, Height = 54, Padding = new Padding(10, 6, 10, 2),
            BackColor = Color.White, WrapContents = false, AutoScroll = true
        };
        acciones.Controls.AddRange(new Control[]
        {
            Boton("Nueva caja", NuevaCaja),
            Boton("Ingresar", (_, _) => RegistrarMovimiento(true)),
            Boton("Egresar", (_, _) => RegistrarMovimiento(false)),
            Boton("Registrar arqueo", RegistrarArqueo),
            Boton("Nueva cuenta bancaria", NuevaCuentaBancaria),
            Boton("Nueva tarjeta", NuevaTarjeta)
        });

        var split = new SplitContainer
        {
            Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterDistance = 190, BackColor = Color.White
        };
        split.Panel1.Controls.Add(PanelGrilla(_grillaCajas, "Cajas"));
        var detalles = new TabControl { Dock = DockStyle.Fill };
        detalles.TabPages.Add(NuevaPagina("Movimientos", _grillaMovimientos));
        detalles.TabPages.Add(NuevaPagina("Arqueos", _grillaArqueos));
        detalles.TabPages.Add(NuevaPagina("Cuentas bancarias", _grillaBancos));
        detalles.TabPages.Add(NuevaPagina("Tarjetas", _grillaTarjetas));
        split.Panel2.Controls.Add(detalles);
        var cuerpo = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 6, 10, 10) };
        cuerpo.Controls.Add(split);

        Controls.Add(cuerpo);
        Controls.Add(acciones);
        Controls.Add(titulo);

        _grillaCajas.SelectionChanged += (_, _) => RefrescarMovimientos();
        Refrescar();
    }

    private static DataGridView NuevaGrilla()
    {
        var grilla = new DataGridView
        {
            ReadOnly = true, AutoGenerateColumns = true, AllowUserToAddRows = false,
            Dock = DockStyle.Fill, BackgroundColor = Color.White, BorderStyle = BorderStyle.None,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect
        };
        EstiloGrilla.Aplicar(grilla);
        return grilla;
    }

    private static TabPage NuevaPagina(string texto, DataGridView grilla)
    {
        var pagina = new TabPage(texto);
        pagina.Controls.Add(grilla);
        return pagina;
    }

    private static Panel PanelGrilla(DataGridView grilla, string texto)
    {
        var panel = new Panel { Dock = DockStyle.Fill };
        panel.Controls.Add(grilla);
        panel.Controls.Add(new Label
        {
            Text = texto, Dock = DockStyle.Top, Height = 24, Font = new Font("Segoe UI", 9, FontStyle.Bold),
            ForeColor = Color.FromArgb(30, 64, 110), Padding = new Padding(4, 4, 0, 0)
        });
        return panel;
    }

    private static Button Boton(string texto, EventHandler accion)
    {
        var b = new Button
        {
            Text = texto, Width = texto.Length > 15 ? 165 : 115, Height = 30,
            Margin = new Padding(8, 6, 0, 0), FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(35, 90, 160), ForeColor = Color.White
        };
        b.FlatAppearance.BorderSize = 0;
        b.Click += accion;
        return b;
    }

    private Caja? CajaSeleccionada()
    {
        if (_grillaCajas.CurrentRow?.Cells["Id"]?.Value is not int id) return null;
        return _app.Tesoreria.Cajas().FirstOrDefault(c => c.Id == id);
    }

    private void Refrescar()
    {
        _grillaCajas.DataSource = null;
        _grillaCajas.DataSource = _app.Tesoreria.Cajas()
            .Select(c => new { c.Id, c.Nombre, c.Saldo, c.Activo }).ToList();
        if (_grillaCajas.Columns["Id"] is { } columna) columna.Visible = false;
        RefrescarMovimientos();
    }

    private void RefrescarMovimientos()
    {
        int? cajaId = CajaSeleccionada()?.Id;
        _grillaMovimientos.DataSource = null;
        _grillaMovimientos.DataSource = _app.Tesoreria.Movimientos(cajaId)
            .OrderByDescending(m => m.Fecha)
            .Select(m => new
            {
                m.Fecha, Tipo = m.Tipo.ToString(), m.Monto, Medio = m.Medio.ToString(),
                m.Concepto, m.Comprobante
            })
            .ToList();

        // AUD-09: lecturas de arqueos, bancos y tarjetas desde los servicios.
        _grillaArqueos.DataSource = null;
        _grillaArqueos.DataSource = _app.Tesoreria.Arqueos(cajaId)
            .OrderByDescending(a => a.Fecha)
            .Select(a => new { a.Fecha, a.SaldoSistema, a.SaldoFisico, a.Diferencia, a.Observaciones })
            .ToList();
        _grillaBancos.DataSource = null;
        _grillaBancos.DataSource = _app.Tesoreria.CuentasBancarias()
            .Select(c => new { c.Nombre, c.Banco, c.Numero, c.Saldo, c.Activo }).ToList();
        _grillaTarjetas.DataSource = null;
        _grillaTarjetas.DataSource = _app.Tesoreria.Tarjetas()
            .Select(t => new { t.Nombre, t.Marca, Medio = t.Medio.ToString(), t.Saldo, t.Activo })
            .ToList();
    }

    private void NuevaCaja(object? sender, EventArgs e)
    {
        var datos = FormEntradaTesoreria.Pedir("Nueva caja", ("Nombre", string.Empty));
        if (datos == null) return;
        if (datos["Nombre"].Length == 0)
        {
            MessageBox.Show("Ingrese el nombre de la caja.", "Tesorería", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        Resultado(_app.Tesoreria.CrearCaja(datos["Nombre"]), "Caja creada.");
    }

    private void RegistrarMovimiento(bool ingreso)
    {
        var datos = FormEntradaTesoreria.Pedir(ingreso ? "Ingresar" : "Egresar",
            ("Id de caja", CajaSeleccionada()?.Id.ToString(CultureInfo.InvariantCulture) ?? string.Empty),
            ("Monto", "0"),
            ("Medio", MedioPago.Efectivo.ToString()),
            ("Concepto", string.Empty));
        if (datos == null) return;

        if (!int.TryParse(datos["Id de caja"], NumberStyles.Integer, CultureInfo.InvariantCulture, out int cajaId)
            || cajaId <= 0)
        {
            MessageBox.Show("Seleccione una caja o ingrese un Id válido.", "Tesorería",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (!decimal.TryParse(datos["Monto"], NumberStyles.Number, CultureInfo.CurrentCulture, out decimal monto)
            || monto <= 0)
        {
            MessageBox.Show("Ingrese un monto válido.", "Tesorería", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (!Enum.TryParse<MedioPago>(datos["Medio"], true, out var medio))
        {
            MessageBox.Show("El medio de pago no es válido.", "Tesorería", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var resultado = ingreso
            ? _app.Tesoreria.Ingresar(cajaId, monto, medio, datos["Concepto"])
            : _app.Tesoreria.Egresar(cajaId, monto, medio, datos["Concepto"]);
        Resultado(resultado, ingreso ? "Ingreso registrado." : "Egreso registrado.");
    }

    private void RegistrarArqueo(object? sender, EventArgs e)
    {
        var datos = FormEntradaTesoreria.Pedir("Registrar arqueo",
            ("Id de caja", CajaSeleccionada()?.Id.ToString(CultureInfo.InvariantCulture) ?? string.Empty),
            ("Saldo físico", "0"),
            ("Observaciones", string.Empty));
        if (datos == null) return;

        if (!int.TryParse(datos["Id de caja"], NumberStyles.Integer, CultureInfo.InvariantCulture, out int cajaId)
            || cajaId <= 0)
        {
            MessageBox.Show("Seleccione una caja o ingrese un Id válido.", "Tesorería",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (!decimal.TryParse(datos["Saldo físico"], NumberStyles.Number, CultureInfo.CurrentCulture,
                out decimal saldoFisico) || saldoFisico < 0)
        {
            MessageBox.Show("Ingrese un saldo físico válido.", "Tesorería", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        Resultado(_app.Tesoreria.RegistrarArqueo(cajaId, saldoFisico, datos["Observaciones"]),
            "Arqueo registrado.");
    }

    private void NuevaCuentaBancaria(object? sender, EventArgs e)
    {
        var datos = FormEntradaTesoreria.Pedir("Nueva cuenta bancaria",
            ("Nombre", string.Empty), ("Banco", string.Empty), ("Número", string.Empty));
        if (datos == null) return;
        if (datos["Nombre"].Length == 0)
        {
            MessageBox.Show("Ingrese el nombre de la cuenta.", "Tesorería", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        Resultado(_app.Tesoreria.CrearCuentaBancaria(datos["Nombre"], datos["Banco"], datos["Número"]),
            "Cuenta bancaria creada.");
    }

    private void NuevaTarjeta(object? sender, EventArgs e)
    {
        var datos = FormEntradaTesoreria.Pedir("Nueva tarjeta",
            ("Nombre", string.Empty), ("Marca", string.Empty), ("Medio", MedioPago.TarjetaCredito.ToString()));
        if (datos == null) return;
        if (datos["Nombre"].Length == 0)
        {
            MessageBox.Show("Ingrese el nombre de la tarjeta.", "Tesorería", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (!Enum.TryParse<MedioPago>(datos["Medio"], true, out var medio))
        {
            MessageBox.Show("El medio de pago no es válido.", "Tesorería", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        Resultado(_app.Tesoreria.CrearTarjeta(datos["Nombre"], datos["Marca"], medio), "Tarjeta creada.");
    }

    private void Resultado(Result resultado, string mensaje)
    {
        MessageBox.Show(resultado ? mensaje : resultado.Error, "Tesorería",
            MessageBoxButtons.OK, resultado ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        Refrescar();
    }

    private sealed class FormEntradaTesoreria : Form
    {
        private readonly Dictionary<string, TextBox> _campos = new();

        private FormEntradaTesoreria(string titulo, IReadOnlyList<(string Etiqueta, string Valor)> campos)
        {
            Text = titulo;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = false;
            MaximizeBox = false;
            ClientSize = new Size(420, campos.Count * 34 + 96);

            var tabla = new TableLayoutPanel
            {
                Dock = DockStyle.Top, Height = campos.Count * 34 + 12, ColumnCount = 2,
                Padding = new Padding(12)
            };
            tabla.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
            tabla.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (int i = 0; i < campos.Count; i++)
            {
                tabla.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
                tabla.Controls.Add(new Label
                {
                    Text = campos[i].Etiqueta, Dock = DockStyle.Fill,
                    TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI", 9)
                }, 0, i);
                var caja = new TextBox { Dock = DockStyle.Fill, Text = campos[i].Valor, Font = new Font("Segoe UI", 9) };
                _campos[campos[i].Etiqueta] = caja;
                tabla.Controls.Add(caja, 1, i);
            }

            var aceptar = new Button
            {
                Text = "Aceptar", DialogResult = DialogResult.OK, Width = 84, Height = 30,
                Location = new Point(ClientSize.Width - 180, ClientSize.Height - 40)
            };
            var cancelar = new Button
            {
                Text = "Cancelar", DialogResult = DialogResult.Cancel, Width = 84, Height = 30,
                Location = new Point(ClientSize.Width - 92, ClientSize.Height - 40)
            };
            AcceptButton = aceptar;
            CancelButton = cancelar;
            Controls.Add(aceptar);
            Controls.Add(cancelar);
            Controls.Add(tabla);
        }

        internal static IReadOnlyDictionary<string, string>? Pedir(string titulo,
            params (string Etiqueta, string Valor)[] campos)
        {
            using var formulario = new FormEntradaTesoreria(titulo, campos);
            return formulario.ShowDialog() != DialogResult.OK
                ? null
                : formulario._campos.ToDictionary(entry => entry.Key, entry => entry.Value.Text.Trim());
        }
    }
}
