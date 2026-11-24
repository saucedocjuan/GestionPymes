using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using GestionPymes.Infrastructure.Backup;
using GestionPymes.Infrastructure.Configuracion;

namespace GestionPymes.UI;

/// <summary>Respaldos con pg_dump y restauración con pg_restore, con confirmación explícita.</summary>
public sealed class FormRespaldos : Form
{
    private readonly RespaldadorPostgres _respaldo;
    private readonly ListBox _lista = new() { Dock = DockStyle.Fill, IntegralHeight = false };

    public FormRespaldos()
    {
        string? cadena = ConfiguracionConexion.ObtenerCadena();
        if (string.IsNullOrWhiteSpace(cadena))
        {
            MessageBox.Show("Configure la base de datos antes de usar los respaldos.", "Respaldos",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            _respaldo = new RespaldadorPostgres("Host=localhost;Port=5432;Database=gestionpymes;Username=postgres");
            Close();
            return;
        }
        _respaldo = new RespaldadorPostgres(cadena);

        Text = "Respaldos de la base de datos";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(620, 420);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        BackColor = Color.FromArgb(246, 248, 251);

        var titulo = new Label
        {
            Text = "Respaldos", Dock = DockStyle.Top, Height = 48,
            Font = new Font("Segoe UI", 16, FontStyle.Bold), ForeColor = Color.FromArgb(30, 64, 110),
            Padding = new Padding(14, 8, 0, 0)
        };
        var nota = new Label
        {
            Text = "La restauración reemplaza todos los datos actuales. Haga un respaldo antes de restaurar.",
            Dock = DockStyle.Top, Height = 34, ForeColor = Color.FromArgb(170, 60, 60),
            Padding = new Padding(14, 6, 0, 0)
        };
        var acciones = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 50, Padding = new Padding(12, 8, 0, 0) };
        acciones.Controls.Add(Boton("Crear respaldo", Crear));
        acciones.Controls.Add(Boton("Abrir carpeta", AbrirCarpeta));
        acciones.Controls.Add(Boton("Restaurar seleccionado", Restaurar));

        Controls.Add(_lista);
        Controls.Add(nota);
        Controls.Add(acciones);
        Controls.Add(titulo);
        Refrescar();
    }

    private static Button Boton(string texto, EventHandler accion)
    {
        var boton = new Button
        {
            Text = texto, Width = Math.Max(130, texto.Length * 8 + 20), Height = 32,
            FlatStyle = FlatStyle.Flat, BackColor = Color.White, Margin = new Padding(6, 0, 0, 0)
        };
        boton.FlatAppearance.BorderColor = Color.FromArgb(200, 210, 225);
        boton.Click += accion;
        return boton;
    }

    private void Refrescar()
    {
        _lista.Items.Clear();
        if (!Directory.Exists(_respaldo.ArchivoDump)) return;
        foreach (string archivo in Directory.GetFiles(_respaldo.ArchivoDump, "*.dump")
                     .OrderByDescending(f => f, StringComparer.OrdinalIgnoreCase))
            _lista.Items.Add(archivo);
    }

    private void Crear(object? sender, EventArgs e)
    {
        try
        {
            string archivo = _respaldo.Crear();
            Refrescar();
            MessageBox.Show("Respaldo creado:\n" + archivo, "Respaldos", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show("No se pudo crear el respaldo:\n" + ex.Message, "Respaldos",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void AbrirCarpeta(object? sender, EventArgs e)
    {
        try
        {
            Directory.CreateDirectory(_respaldo.ArchivoDump);
            Process.Start(new ProcessStartInfo(_respaldo.ArchivoDump) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show("No se pudo abrir la carpeta:\n" + ex.Message, "Respaldos",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void Restaurar(object? sender, EventArgs e)
    {
        if (_lista.SelectedItem is not string archivo)
        {
            MessageBox.Show("Seleccione un respaldo de la lista.", "Respaldos",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var aviso = MessageBox.Show(
            "Se reemplazarán TODOS los datos actuales con:\n" + archivo + "\n\n¿Continuar?",
            "Restauración", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
        if (aviso != DialogResult.Yes) return;
        try
        {
            _respaldo.Restaurar(archivo);
            MessageBox.Show("Restauración completada. Reinicie la aplicación.", "Respaldos",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show("No se pudo restaurar:\n" + ex.Message, "Respaldos",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
