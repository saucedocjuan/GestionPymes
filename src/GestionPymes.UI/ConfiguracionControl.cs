using System.Drawing;
using System.Windows.Forms;
using GestionPymes.Application.Authorization;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;
using GestionPymes.Infrastructure.Configuracion;
using GestionPymes.Infrastructure.Persistencia;

namespace GestionPymes.UI;

public sealed class ConfiguracionControl : UserControl
{
    private readonly ServiciosApp _app;
    private readonly Dictionary<string, TextBox> _campos = new();
    private readonly Dictionary<Modulo, CheckBox> _modulos = new();
    private readonly CheckBox _electronicoActivo = new() { Text = "Facturación electrónica activa", Dock = DockStyle.Fill };
    private readonly CheckBox _electronicoSimulado = new() { Text = "Modo simulado (CAE NO válido ante AFIP)", Dock = DockStyle.Fill };

    public ConfiguracionControl(ServiciosApp app)
    {
        _app = app;
        var titulo = new Label { Text = "Configuración de la empresa", Dock = DockStyle.Top, Height = 46, Font = new Font("Segoe UI", 16, FontStyle.Bold), ForeColor = Color.FromArgb(30, 64, 110), Padding = new Padding(8, 6, 0, 0) };
        string[] nombres =
        {
            "Nombre", "Cuit", "Direccion", "Telefono", "Email", "SimboloMoneda", "AlicuotaIva",
            "PuntoVenta", "DiasVencimiento", "CuentaVentas", "CuentaCompras", "CuentaIva", "CuentaCaja",
            "CertificadoPath", "CuitFacturador"
        };
        string[] etiquetas =
        {
            "Nombre", "CUIT", "Dirección", "Teléfono", "Email", "Símbolo monetario", "Alícuota IVA (%)",
            "Punto de venta", "Días de vencimiento", "Cuenta Ventas", "Cuenta Compras", "Cuenta IVA", "Cuenta Caja",
            "Certificado AFIP (.pfx)", "CUIT facturador"
        };

        var tabla = new TableLayoutPanel
        {
            Dock = DockStyle.Top, Height = 32 * (nombres.Length + 2) + 24,
            ColumnCount = 2, RowCount = nombres.Length + 2, Padding = new Padding(14),
            AutoScroll = true
        };
        tabla.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 210));
        tabla.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < tabla.RowCount; i++) tabla.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));

        var config = _app.Configuracion.Obtener();
        for (int i = 0; i < nombres.Length; i++)
        {
            tabla.Controls.Add(new Label { Text = etiquetas[i], Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, i);
            var caja = new TextBox { Dock = DockStyle.Fill, Text = typeof(EmpresaConfig).GetProperty(nombres[i])!.GetValue(config)?.ToString() ?? string.Empty };
            _campos[nombres[i]] = caja;
            tabla.Controls.Add(caja, 1, i);
        }
        _electronicoActivo.Checked = config.ElectronicoActivo;
        _electronicoSimulado.Checked = config.ElectronicoModoSimulado;
        tabla.Controls.Add(new Label { Text = "Electrónica", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, nombres.Length);
        tabla.Controls.Add(_electronicoActivo, 1, nombres.Length);
        tabla.Controls.Add(new Label { Text = "Modo", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, nombres.Length + 1);
        tabla.Controls.Add(_electronicoSimulado, 1, nombres.Length + 1);

        var activos = string.IsNullOrWhiteSpace(config.ModulosActivos)
            ? new HashSet<Modulo>(Enum.GetValues<Modulo>())
            : config.ModulosActivos.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(s => Enum.TryParse<Modulo>(s, ignoreCase: true, out _))
                .Select(s => Enum.Parse<Modulo>(s, ignoreCase: true)).ToHashSet();
        var panelModulos = new GroupBox
        {
            Text = "Módulos activos", Dock = DockStyle.Top, Height = 86,
            Padding = new Padding(8, 4, 8, 4)
        };
        var filaModulos = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, WrapContents = true };
        foreach (var modulo in Permisos.ModulosOpcionales)
        {
            var casilla = new CheckBox
            {
                Text = Permisos.EtiquetaModulo(modulo), Checked = activos.Contains(modulo),
                AutoSize = true, Margin = new Padding(8, 2, 8, 2)
            };
            _modulos[modulo] = casilla;
            filaModulos.Controls.Add(casilla);
        }
        panelModulos.Controls.Add(filaModulos);

        int y = tabla.Height + panelModulos.Height + 12;
        var guardar = new Button { Text = "Guardar", Width = 120, Height = 32, Location = new Point(14, y), BackColor = Color.FromArgb(35, 90, 160), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
        guardar.FlatAppearance.BorderSize = 0;
        guardar.Click += (_, _) => Guardar();

        var baseDatos = new Button
        {
            Text = "Configurar base de datos...", Width = 220, Height = 32,
            Location = new Point(150, y), FlatStyle = FlatStyle.Flat,
            ForeColor = Color.FromArgb(35, 90, 160)
        };
        baseDatos.FlatAppearance.BorderSize = 0;
        baseDatos.Click += (_, _) => ConfigurarBase();

        var respaldos = new Button
        {
            Text = "Respaldos y restauración...", Width = 220, Height = 32,
            Location = new Point(390, y), FlatStyle = FlatStyle.Flat,
            ForeColor = Color.FromArgb(35, 90, 160)
        };
        respaldos.FlatAppearance.BorderSize = 0;
        respaldos.Click += (_, _) =>
        {
            if (!Permisos.Puede(_app.Sesion.Rol, Modulo.Configuracion, Accion.Editar))
            {
                MessageBox.Show("Su rol no puede crear ni restaurar respaldos.", "Respaldos",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using var dialogo = new FormRespaldos(_app);
            dialogo.ShowDialog();
        };

        var backups = new Button
        {
            Text = "Backup programado...", Width = 220, Height = 32,
            Location = new Point(630, y), FlatStyle = FlatStyle.Flat,
            ForeColor = Color.FromArgb(35, 90, 160)
        };
        backups.FlatAppearance.BorderSize = 0;
        backups.Click += (_, _) => ConfigurarBackup();

        Controls.Add(backups);
        Controls.Add(respaldos);
        Controls.Add(baseDatos);
        Controls.Add(guardar);
        Controls.Add(tabla);
        Controls.Add(panelModulos);
        Controls.Add(titulo);
    }

    private void ConfigurarBackup()
    {
        using var dialogo = new FormBackupProgramado(_app);
        dialogo.ShowDialog();
    }

    private void ConfigurarBase()
    {
        if (!Permisos.Puede(_app.Sesion.Rol, Modulo.Configuracion, Accion.Editar))
        {
            MessageBox.Show("Su rol no puede cambiar la base de datos.", "Base de datos",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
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
        config.PuntoVenta = int.TryParse(_campos["PuntoVenta"].Text, out int punto) && punto > 0 ? punto : 1;
        config.DiasVencimiento = int.TryParse(_campos["DiasVencimiento"].Text, out int dias) && dias >= 0 ? dias : 30;
        config.CuentaVentas = _campos["CuentaVentas"].Text.Trim();
        config.CuentaCompras = _campos["CuentaCompras"].Text.Trim();
        config.CuentaIva = _campos["CuentaIva"].Text.Trim();
        config.CuentaCaja = _campos["CuentaCaja"].Text.Trim();
        config.CertificadoPath = _campos["CertificadoPath"].Text.Trim();
        config.CuitFacturador = _campos["CuitFacturador"].Text.Trim();
        config.ElectronicoActivo = _electronicoActivo.Checked;
        config.ElectronicoModoSimulado = _electronicoSimulado.Checked;
        config.ModulosActivos = string.Join(",", Enum.GetValues<Modulo>()
            .Where(m => !Permisos.EsModuloOpcional(m)
                || (_modulos.TryGetValue(m, out var casilla) && casilla.Checked))
            .Select(m => m.ToString()));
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
