using System.Drawing;
using System.Windows.Forms;
using GestionPymes.Application.Servicios;
using GestionPymes.Domain;
using GestionPymes.UI.Impresion;

namespace GestionPymes.UI;

/// <summary>Importador CSV/XLSX. Sólo muestra una vista previa y alta validada por los servicios.</summary>
public sealed class ImportacionControl : UserControl
{
    private readonly ServiciosApp _app;
    private readonly ComboBox _modulo = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 190 };
    private readonly TextBox _ruta = new() { Width = 330, ReadOnly = true };
    private readonly DataGridView _grilla = new()
    {
        ReadOnly = true, AutoGenerateColumns = true, AllowUserToAddRows = false,
        Dock = DockStyle.Fill, BackgroundColor = Color.White, BorderStyle = BorderStyle.None
    };
    private readonly Label _aviso = new() { Dock = DockStyle.Bottom, Height = 46, ForeColor = Color.FromArgb(110, 120, 135) };
    private ImportacionService.TablaLeida _tabla = new();

    public ImportacionControl(ServiciosApp app)
    {
        _app = app;
        var titulo = new Label
        {
            Text = "Importar datos", Dock = DockStyle.Top, Height = 46,
            Font = new Font("Segoe UI", 16, FontStyle.Bold),
            ForeColor = Color.FromArgb(30, 64, 110), Padding = new Padding(8, 6, 0, 0)
        };

        var filtros = new FlowLayoutPanel
        {
            Dock = DockStyle.Top, Height = 58, Padding = new Padding(10, 4, 10, 2), BackColor = Color.White
        };
        _modulo.DataSource = ImportacionService.ModulosSoportados;
        filtros.Controls.AddRange(new Control[]
        {
            Etiqueta("Módulo"), _modulo, Boton("Elegir archivo", ElegirArchivo),
            Boton("Vista previa", VistaPrevia), Boton("Importar", Importar)
        });

        var ruta = new FlowLayoutPanel
        {
            Dock = DockStyle.Top, Height = 40, Padding = new Padding(10, 2, 10, 0), BackColor = Color.White
        };
        ruta.Controls.AddRange(new Control[] { Etiqueta("Archivo"), _ruta });

        var panel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 6, 10, 10) };
        panel.Controls.Add(_grilla);
        Controls.Add(_aviso);
        Controls.Add(panel);
        Controls.Add(ruta);
        Controls.Add(filtros);
        Controls.Add(titulo);
        EstiloGrilla.Aplicar(_grilla);
        _aviso.Text = "El archivo debe tener encabezados. Cabeceras admitidas en español o sin tildes.";
    }

    private static Label Etiqueta(string texto) => new()
    {
        Text = texto, AutoSize = true, Padding = new Padding(2, 10, 4, 0), Font = new Font("Segoe UI", 9)
    };

    private static Button Boton(string texto, EventHandler accion)
    {
        var b = new Button
        {
            Text = texto, Width = 120, Height = 30, Margin = new Padding(8, 6, 0, 0),
            FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(35, 90, 160), ForeColor = Color.White
        };
        b.FlatAppearance.BorderSize = 0;
        b.Click += accion;
        return b;
    }

    private Modulo ModuloSeleccionado => _modulo.SelectedItem is Modulo m ? m : Modulo.Clientes;

    private void ElegirArchivo(object? sender, EventArgs e)
    {
        using var dlg = new OpenFileDialog { Filter = "CSV o Excel|*.csv;*.xlsx" };
        if (dlg.ShowDialog() != DialogResult.OK) return;
        _ruta.Text = dlg.FileName;
        VistaPrevia(sender, e);
    }

    private void VistaPrevia(object? sender, EventArgs e)
    {
        _tabla = _app.Importacion.Leer(_ruta.Text);
        if (_tabla.Errores.Count > 0)
        {
            _grilla.DataSource = null;
            _aviso.Text = string.Join(" ", _tabla.Errores);
            return;
        }
        _grilla.DataSource = null;
        _grilla.DataSource = _tabla.Filas.Take(200).ToList();
        _aviso.Text = $"{_tabla.Filas.Count} fila(s), {_tabla.Cabeceras.Count} columna(s). Revise antes de importar.";
    }

    private void Importar(object? sender, EventArgs e)
    {
        var informe = _app.Importacion.Importar(_ruta.Text, ModuloSeleccionado);
        if (informe.Errores.Count > 0 && informe.Importadas == 0)
        {
            _aviso.Text = string.Join(" ", informe.Errores.Take(5));
            return;
        }
        _aviso.Text = $"Importadas {informe.Importadas} de {informe.Leidas} fila(s). "
            + (informe.Errores.Count == 0 ? string.Empty : "Errores: " + string.Join(" | ", informe.Errores.Take(5)));
    }
}
