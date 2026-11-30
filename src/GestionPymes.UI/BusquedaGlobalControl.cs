using System.Drawing;
using System.Windows.Forms;
using GestionPymes.Application.Servicios;
using GestionPymes.Domain;

namespace GestionPymes.UI;

/// <summary>Búsqueda global: un solo cuadro para clientes, comprobantes y más. Los resultados se filtran por permiso y empresa.</summary>
public sealed class BusquedaGlobalControl : UserControl
{
    private readonly ServiciosApp _app;
    private readonly TextBox _texto = new() { Width = 320 };
    private readonly DataGridView _grilla = new()
    {
        ReadOnly = true, AutoGenerateColumns = true, AllowUserToAddRows = false,
        Dock = DockStyle.Fill, BackgroundColor = Color.White, BorderStyle = BorderStyle.None
    };
    private readonly Label _aviso = new() { Dock = DockStyle.Bottom, Height = 30, ForeColor = Color.FromArgb(110, 120, 135) };

    public BusquedaGlobalControl(ServiciosApp app)
    {
        _app = app;
        var titulo = new Label
        {
            Text = "Búsqueda global", Dock = DockStyle.Top, Height = 46,
            Font = new Font("Segoe UI", 16, FontStyle.Bold),
            ForeColor = Color.FromArgb(30, 64, 110), Padding = new Padding(8, 6, 0, 0)
        };

        var filtros = new FlowLayoutPanel
        {
            Dock = DockStyle.Top, Height = 56, Padding = new Padding(10, 4, 10, 2), BackColor = Color.White
        };
        var buscar = new Button
        {
            Text = "Buscar", Width = 110, Height = 30, Margin = new Padding(8, 6, 0, 0),
            FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(35, 90, 160), ForeColor = Color.White
        };
        buscar.FlatAppearance.BorderSize = 0;
        buscar.Click += (_, _) => Buscar();
        _texto.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) Buscar(); };
        filtros.Controls.AddRange(new Control[]
        {
            new Label { Text = "Texto", AutoSize = true, Padding = new Padding(2, 10, 4, 0), Font = new Font("Segoe UI", 9) },
            _texto, buscar
        });

        var panel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 6, 10, 10) };
        panel.Controls.Add(_grilla);
        Controls.Add(_aviso);
        Controls.Add(panel);
        Controls.Add(filtros);
        Controls.Add(titulo);
        EstiloGrilla.Aplicar(_grilla);
        _aviso.Text = "Escriba al menos 2 caracteres. Sólo se muestran módulos que su rol puede consultar.";
    }

    private void Buscar()
    {
        if (!_app.Sesion.Autenticado)
        {
            _aviso.Text = "Inicie sesión para buscar.";
            return;
        }
        var resultados = _app.Busqueda.Buscar(_texto.Text);
        _grilla.DataSource = null;
        _grilla.DataSource = resultados.Select(r => new
        {
            r.Modulo, r.Tipo, r.Id, r.Titulo, r.Detalle,
            Fecha = r.Fecha?.ToString("dd/MM/yyyy") ?? string.Empty
        }).ToList();
        _aviso.Text = resultados.Count == 0
            ? "Sin coincidencias en los módulos habilitados para su rol."
            : $"{resultados.Count} coincidencia(s).";
    }

    /// <summary>Expone el texto para las pruebas de UI sin depender de ShowDialog.</summary>
    internal void EscribirTexto(string valor)
    {
        _texto.Text = valor;
        Buscar();
    }

    internal DataGridView Grilla => _grilla;
}
