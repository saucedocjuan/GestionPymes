using System.Drawing;
using System.Windows.Forms;
using GestionPymes.Application.Authorization;
using GestionPymes.Application.Servicios;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;

namespace GestionPymes.UI;

public sealed class FormPrincipal : Form
{
    private readonly ServiciosApp _app;
    private readonly Panel _contenedor = new() { Dock = DockStyle.Fill, Padding = new Padding(14) };
    private readonly StatusStrip _estado = new();
    private readonly ToolStripStatusLabel _etiquetaUsuario = new();
    private readonly ToolStripStatusLabel _etiquetaEmpresa = new();
    private UserControl? _actual;
    private readonly System.Windows.Forms.Timer _temporizadorBackup = new() { Interval = 60_000 };

    public FormPrincipal(ServiciosApp app)
    {
        _app = app;
        Text = "Gestión PYME";
        StartPosition = FormStartPosition.CenterScreen;
        WindowState = FormWindowState.Maximized;
        MinimumSize = new Size(1024, 700);
        BackColor = Color.FromArgb(244, 246, 250);
        Icon = SystemIcons.Application;

        var menu = new MenuStrip { BackColor = Color.White, RenderMode = ToolStripRenderMode.System };
        AgregarMenu(menu, "Inicio", Modulo.Inicio, () => new DashboardControl(_app));
        menu.Items.Add(new ToolStripSeparator());
        AgregarMenu(menu, "Clientes", Modulo.Clientes, () => CrudControl<Cliente>.ParaClientes(_app));
        AgregarMenu(menu, "Proveedores", Modulo.Proveedores, () => CrudControl<Proveedor>.ParaProveedores(_app));
        AgregarMenu(menu, "Productos", Modulo.Productos, () => CrudControl<Producto>.ParaProductos(_app));
        AgregarMenu(menu, "Inventario", Modulo.Inventario, () => new InventarioControl(_app));
        menu.Items.Add(new ToolStripSeparator());
        AgregarMenu(menu, "Facturación", Modulo.Facturacion, () => new FacturasControl(_app));
        AgregarMenu(menu, "Compras", Modulo.Compras, () => new ComprasControl(_app));
        AgregarMenu(menu, "Cuentas", Modulo.Cuentas, () => new CuentasControl(_app));
        AgregarMenu(menu, "Reportes", Modulo.Reportes, () => new ReportesControl(_app));
        AgregarMenu(menu, "Buscar", Modulo.Reportes, () => new BusquedaGlobalControl(_app));
        AgregarMenu(menu, "Exportar", Modulo.Reportes, () => new ExportacionControl(_app));
        AgregarMenu(menu, "Importar", Modulo.Clientes, () => new ImportacionControl(_app));
        menu.Items.Add(new ToolStripSeparator());
        AgregarMenu(menu, "Usuarios", Modulo.Usuarios, () => new UsuariosControl(_app));
        AgregarMenu(menu, "Auditoría", Modulo.Auditoria, () => new AuditoriaControl(_app));
        AgregarMenu(menu, "Configuración", Modulo.Configuracion, () => new ConfiguracionControl(_app));
        AgregarMenu(menu, "Empresas", Modulo.Configuracion, () => new EmpresasControl(_app));
        menu.Items.Add(new ToolStripSeparator());
        AgregarMenu(menu, "Fact. electrónica", Modulo.Electronica, () => new ElectronicaControl(_app));
        AgregarMenu(menu, "Contabilidad", Modulo.Contabilidad, () => new ContabilidadControl(_app));
        AgregarMenu(menu, "Tesorería", Modulo.Tesoreria, () => new TesoreriaControl(_app));
        AgregarMenu(menu, "Sucursales", Modulo.Sucursales, () => new SucursalesControl(_app));
        AgregarMenu(menu, "Reportes avanzados", Modulo.ReportesAvanzados, () => new ReportesAvanzadosControl(_app));

        var sistema = new ToolStripMenuItem("Sistema");
        var respaldar = new ToolStripMenuItem("Respaldar ahora");
        respaldar.Click += (_, _) =>
        {
            if (!Permisos.Puede(_app.Sesion.Rol, Modulo.Actualizaciones, Accion.Crear))
            {
                MessageBox.Show("Su rol no puede crear respaldos.", "Acceso denegado", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            var resultado = _app.Backup.Ejecutar();
            MessageBox.Show(resultado.Exito ? "Respaldo creado y verificado." : resultado.Error,
                "Respaldos", MessageBoxButtons.OK, resultado.Exito ? MessageBoxIcon.Information : MessageBoxIcon.Error);
        };
        var actualizar = new ToolStripMenuItem("Buscar actualizaciones");
        actualizar.Click += async (_, _) =>
        {
            try
            {
            if (!Permisos.Puede(_app.Sesion.Rol, Modulo.Actualizaciones, Accion.Editar))
            {
                MessageBox.Show("Su rol no puede instalar actualizaciones.", "Acceso denegado", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            var disponible = await _app.Actualizador.VersionDisponible("saucedocjuan/GestionPymes");
            var actual = ActualizadorService.VersionActual();
            if (disponible == null)
            {
                MessageBox.Show("No se pudo consultar GitHub o no hay releases publicados.", "Actualizaciones",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (actual != null && disponible <= new Version(actual.Major, actual.Minor, actual.Build))
            {
                MessageBox.Show($"Ya tiene la versión {actual}.", "Actualizaciones", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string destino = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "GestionPymes", "actualizaciones");
            var resultado = await _app.Actualizador.DescargarYPreparar("saucedocjuan/GestionPymes", destino);
            MessageBox.Show(resultado.Exito
                ? $"Versión {disponible} descargada en {destino}. Reinicie la aplicación para aplicarla."
                : resultado.Error, "Actualizaciones", MessageBoxButtons.OK,
                resultado.Exito ? MessageBoxIcon.Information : MessageBoxIcon.Error);
            }
            catch (Exception ex)
            {
                MessageBox.Show("No se pudo completar la actualización: " + ex.Message, "Actualizaciones",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        };
        sistema.DropDownItems.AddRange(new ToolStripItem[] { respaldar, actualizar });
        menu.Items.Add(sistema);

        var seguridad = new ToolStripMenuItem("Seguridad");
        var cambiarClave = new ToolStripMenuItem("Cambiar contraseña");
        cambiarClave.Click += (_, _) =>
        {
            using var dialogo = new FormCambiarClave(_app, obligatorio: false);
            dialogo.ShowDialog(this);
        };
        var cerrarSesion = new ToolStripMenuItem("Cerrar sesión");
        cerrarSesion.Click += (_, _) =>
        {
            DialogResult = DialogResult.Retry;
            Close();
        };
        seguridad.DropDownItems.AddRange(new ToolStripItem[] { cambiarClave, cerrarSesion });
        menu.Items.Add(seguridad);

        var salir = new ToolStripMenuItem("Salir");
        salir.Click += (_, _) => Close();
        menu.Items.Add(salir);

        _etiquetaUsuario.Spring = true;
        _etiquetaUsuario.TextAlign = ContentAlignment.MiddleLeft;
        _estado.Items.AddRange(new ToolStripItem[] { _etiquetaUsuario, _etiquetaEmpresa });
        _estado.BackColor = Color.White;

        Controls.Add(_contenedor);
        Controls.Add(_estado);
        Controls.Add(menu);
        MainMenuStrip = menu;

        _etiquetaUsuario.Text = $"  {_app.Sesion.Nombre} · {_app.Sesion.Rol}";
        _etiquetaEmpresa.Text = _app.Configuracion.Obtener().Nombre + "   ";
        _app.Sesion.Cambiado += (_, _) => _etiquetaUsuario.Text = _app.Sesion.Autenticado
            ? $"  {_app.Sesion.Nombre} · {_app.Sesion.Rol}" : "  Sin sesión";

        Abrir(new DashboardControl(_app));

        // AUD-11: el temporizador sólo corre con permiso de creación y backup activo.
        // Así un rol sin permisos no ensucia la barra de estado cada minuto.
        void SincronizarTemporizador()
        {
            bool puede = Permisos.Puede(_app.Sesion.Rol, Modulo.Actualizaciones, Accion.Crear)
                && _app.Backup.Actual is { Activo: true };
            if (puede) _temporizadorBackup.Start();
            else _temporizadorBackup.Stop();
        }

        _temporizadorBackup.Tick += (_, _) =>
        {
            if (!Permisos.Puede(_app.Sesion.Rol, Modulo.Actualizaciones, Accion.Crear)) return;
            if (!_app.Backup.DebeEjecutarAhora(_app.Reloj.Ahora)) return;
            var resultado = _app.Backup.Ejecutar();
            _etiquetaEmpresa.Text = resultado.Exito
                ? "Respaldo automático OK   "
                : "Respaldo automático falló: " + resultado.Error;
        };
        _app.Sesion.Cambiado += (_, _) => SincronizarTemporizador();
        SincronizarTemporizador();
        FormClosing += (_, _) =>
        {
            _temporizadorBackup.Stop();
            _temporizadorBackup.Dispose();
        };
    }

    private void AgregarMenu(MenuStrip menu, string texto, Modulo modulo, Func<UserControl> fabrica)
    {
        // PER-04: un módulo desactivado ni aparece ni se puede invocar.
        if (!Permisos.ModuloActivo(modulo)) return;
        var item = new ToolStripMenuItem(texto);
        item.Click += (_, _) =>
        {
            if (!Permisos.Puede(_app.Sesion.Rol, modulo, Accion.Leer))
            {
                MessageBox.Show($"Su rol ({_app.Sesion.Rol}) no tiene acceso a {texto}.", "Acceso denegado",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            Abrir(fabrica());
        };
        menu.Items.Add(item);
    }

    private void Abrir(UserControl control)
    {
        _actual?.Dispose();
        _contenedor.Controls.Clear();
        _actual = control;
        control.Dock = DockStyle.Fill;
        _contenedor.Controls.Add(control);
    }
}
