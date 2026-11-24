using System.Drawing;
using System.Windows.Forms;
using GestionPymes.Domain.Entities;
using GestionPymes.Infrastructure.Configuracion;
using GestionPymes.Infrastructure.Persistencia;

namespace GestionPymes.UI;

public sealed class ConfiguracionControl : UserControl
{
    private readonly ServiciosApp _app;
    private readonly Dictionary<string, TextBox> _campos = new();

    public ConfiguracionControl(ServiciosApp app)
    {
        _app = app;
        var titulo = new Label { Text = "Configuración de la empresa", Dock = DockStyle.Top, Height = 46, Font = new Font("Segoe UI", 16, FontStyle.Bold), ForeColor = Color.FromArgb(30, 64, 110), Padding = new Padding(8, 6, 0, 0) };
        var tabla = new TableLayoutPanel { Dock = DockStyle.Top, Height = 300, ColumnCount = 2, RowCount = 7, Padding = new Padding(14) };
        tabla.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 180));
        tabla.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < 7; i++) tabla.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));

        string[] nombres = { "Nombre", "Cuit", "Direccion", "Telefono", "Email", "SimboloMoneda", "AlicuotaIva" };
        string[] etiquetas = { "Nombre", "CUIT", "Dirección", "Teléfono", "Email", "Símbolo monetario", "Alícuota IVA (%)" };
        var config = _app.Configuracion.Obtener();
        for (int i = 0; i < nombres.Length; i++)
        {
            tabla.Controls.Add(new Label { Text = etiquetas[i], Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, i);
            var caja = new TextBox { Dock = DockStyle.Fill, Text = typeof(EmpresaConfig).GetProperty(nombres[i])!.GetValue(config)?.ToString() ?? string.Empty };
            _campos[nombres[i]] = caja;
            tabla.Controls.Add(caja, 1, i);
        }

        var guardar = new Button { Text = "Guardar", Width = 120, Height = 32, Location = new Point(200, 330), BackColor = Color.FromArgb(35, 90, 160), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
        guardar.FlatAppearance.BorderSize = 0;
        guardar.Click += (_, _) => Guardar();

        var baseDatos = new Button
        {
            Text = "Configurar base de datos...", Width = 220, Height = 32,
            Location = new Point(340, 330), FlatStyle = FlatStyle.Flat,
            ForeColor = Color.FromArgb(35, 90, 160)
        };
        baseDatos.FlatAppearance.BorderSize = 0;
        baseDatos.Click += (_, _) => ConfigurarBase();

        var respaldos = new Button
        {
            Text = "Respaldos y restauración...", Width = 220, Height = 32,
            Location = new Point(340, 368), FlatStyle = FlatStyle.Flat,
            ForeColor = Color.FromArgb(35, 90, 160)
        };
        respaldos.FlatAppearance.BorderSize = 0;
        respaldos.Click += (_, _) =>
        {
            using var dialogo = new FormRespaldos();
            dialogo.ShowDialog();
        };
        Controls.Add(respaldos);
        Controls.Add(baseDatos);
        Controls.Add(guardar);
        Controls.Add(tabla);
        Controls.Add(titulo);
    }

    private static void ConfigurarBase()
    {
        using var dialogo = new FormCadenaConexion(ConfiguracionConexion.ObtenerCadena());
        if (dialogo.ShowDialog() != DialogResult.OK) return;
        try
        {
            var aplicadas = MigradorEsquema.Aplicar(dialogo.Cadena);
            ConfiguracionConexion.Guardar(dialogo.Cadena);
            MessageBox.Show("Base conectada. Migraciones aplicadas: " + aplicadas.Count +
                ". Reinicie la aplicación para usar PostgreSQL.", "Base de datos",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show("No se pudo configurar la base:\n" + ex.Message, "Base de datos",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void Guardar()
    {
        var config = _app.Configuracion.Obtener();
        config.Nombre = _campos["Nombre"].Text;
        config.Cuit = _campos["Cuit"].Text;
        config.Direccion = _campos["Direccion"].Text;
        config.Telefono = _campos["Telefono"].Text;
        config.Email = _campos["Email"].Text;
        config.SimboloMoneda = string.IsNullOrWhiteSpace(_campos["SimboloMoneda"].Text) ? "$" : _campos["SimboloMoneda"].Text;
        if (!decimal.TryParse(_campos["AlicuotaIva"].Text, out decimal alicuota))
        {
            MessageBox.Show("La alícuota debe ser un número.", "Configuración", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        config.AlicuotaIva = alicuota;
        var resultado = _app.Configuracion.Guardar(config);
        MessageBox.Show(resultado ? "Configuración guardada." : resultado.Error, "Configuración",
            MessageBoxButtons.OK, resultado ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
    }
}
