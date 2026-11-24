using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace GestionPymes.UI;

/// <summary>
/// Respaldos con pg_dump y restauración con pg_restore. Todas las operaciones
/// pasan por BackupService: permisos, auditoría y validación de ruta (SEC-07).
/// </summary>
public sealed class FormRespaldos : Form
{
    private readonly ServiciosApp _app;
    private readonly ListBox _lista = new() { Dock = DockStyle.Fill, IntegralHeight = false };

    private string Directorio => string.IsNullOrWhiteSpace(_app.Backup.Actual?.Destino)
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GestionPymes", "respaldos")
        : _app.Backup.Actual.Destino;

    public FormRespaldos(ServiciosApp app)
    {
        _app = app;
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
        if (!Directory.Exists(Directorio)) return;
        foreach (string archivo in Directory.GetFiles(Directorio, "*.dump")
                     .OrderByDescending(f => f, StringComparer.OrdinalIgnoreCase))
            _lista.Items.Add(archivo);
    }

    private void Crear(object? sender, EventArgs e)
    {
        var resultado = _app.Backup.Ejecutar();
        if (!resultado)
        {
            MessageBox.Show(resultado.Error, "Respaldos", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        Refrescar();
        MessageBox.Show("Respaldo creado y verificado.", "Respaldos", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void AbrirCarpeta(object? sender, EventArgs e)
    {
        try
        {
            Directory.CreateDirectory(Directorio);
            Process.Start(new ProcessStartInfo(Directorio) { UseShellExecute = true });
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
        var resultado = _app.Backup.Restaurar(archivo);
        MessageBox.Show(resultado.Exito
                ? "Restauración completada. Reinicie la aplicación."
                : resultado.Error,
            "Restauración", MessageBoxButtons.OK,
            resultado.Exito ? MessageBoxIcon.Information : MessageBoxIcon.Error);
    }
}
