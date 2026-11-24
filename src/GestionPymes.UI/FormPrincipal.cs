using System.Drawing;
using System.Windows.Forms;
using GestionPymes.Application.Authorization;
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
        menu.Items.Add(new ToolStripSeparator());
        AgregarMenu(menu, "Usuarios", Modulo.Usuarios, () => new UsuariosControl(_app));
        AgregarMenu(menu, "Configuración", Modulo.Configuracion, () => new ConfiguracionControl(_app));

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
        FormClosing += (_, _) => _app.UoW.GuardarCambios();
    }

    private void AgregarMenu(MenuStrip menu, string texto, Modulo modulo, Func<UserControl> fabrica)
    {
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
