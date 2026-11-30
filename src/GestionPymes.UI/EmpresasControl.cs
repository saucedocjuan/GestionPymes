using System.Drawing;
using System.Windows.Forms;
using GestionPymes.Application.Authorization;
using GestionPymes.Domain;
using GestionPymes.Domain.Common;
using GestionPymes.Domain.Entities;

namespace GestionPymes.UI;

/// <summary>MULTI-01: alta y cambio de empresa activa. No muestra datos de otras empresas.</summary>
public sealed class EmpresasControl : UserControl
{
    private readonly ServiciosApp _app;
    private readonly ListBox _lista = new() { Dock = DockStyle.Fill, DisplayMember = nameof(Empresa.Nombre) };
    private readonly TextBox _nombre = new() { Dock = DockStyle.Fill };
    private readonly Button _crear = new() { Text = "Nueva empresa", Width = 140, Height = 32 };
    private readonly Button _seleccionar = new() { Text = "Usar empresa", Width = 140, Height = 32 };
    private readonly Label _aviso = new() { Dock = DockStyle.Bottom, Height = 34, ForeColor = Color.FromArgb(170, 50, 50) };

    public EmpresasControl(ServiciosApp app)
    {
        _app = app;
        var titulo = new Label
        {
            Text = "Empresas", Dock = DockStyle.Top, Height = 46,
            Font = new Font("Segoe UI", 16, FontStyle.Bold),
            ForeColor = Color.FromArgb(30, 64, 110), Padding = new Padding(8, 6, 0, 0)
        };

        var acciones = new FlowLayoutPanel
        {
            Dock = DockStyle.Top, Height = 48, AutoScroll = true,
            Padding = new Padding(8, 4, 8, 4)
        };
        acciones.Controls.AddRange(new Control[] { _nombre, _crear, _seleccionar });
        _nombre.Width = 260;
        foreach (var boton in new[] { _crear, _seleccionar })
        {
            boton.FlatStyle = FlatStyle.Flat;
            boton.BackColor = Color.White;
            boton.Margin = new Padding(6, 0, 0, 0);
        }

        var panel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 4, 10, 4) };
        panel.Controls.Add(_lista);

        Controls.Add(_aviso);
        Controls.Add(panel);
        Controls.Add(acciones);
        Controls.Add(titulo);

        bool puedeEditar = Permisos.Puede(_app.Sesion.Rol, Modulo.Configuracion, Accion.Editar);
        _crear.Enabled = puedeEditar;
        _seleccionar.Enabled = puedeEditar;
        _crear.Click += (_, _) => Crear();
        _seleccionar.Click += (_, _) => Seleccionar();
        Refrescar();
    }

    private void Refrescar()
    {
        var empresas = _app.Empresas.Listar().ToList();
        _lista.DataSource = null;
        _lista.DataSource = empresas;
        int indice = empresas.FindIndex(e => e.Id == ContextoEmpresa.Id);
        if (!_lista.IsHandleCreated || indice < 0 || indice >= _lista.Items.Count) return;
        _lista.SelectedIndex = indice;
    }

    private void Crear()
    {
        var resultado = _app.Empresas.Crear(_nombre.Text);
        _aviso.Text = resultado ? "Empresa creada." : resultado.Error;
        if (resultado) { _nombre.Clear(); Refrescar(); }
    }

    private void Seleccionar()
    {
        if (_lista.SelectedItem is not Empresa empresa) return;
        var resultado = _app.Empresas.Seleccionar(empresa.Id);
        _aviso.Text = resultado
            ? "Empresa activa cambiada. Cierre y reabra las pantallas para ver sus datos."
            : resultado.Error;
    }
}
