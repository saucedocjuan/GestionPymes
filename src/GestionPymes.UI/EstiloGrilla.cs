using System.Drawing;
using System.Globalization;
using System.Reflection;
using System.Windows.Forms;

namespace GestionPymes.UI;

/// <summary>
/// Estilo y formato homogéneo para todos los DataGridView de la aplicación.
/// Se engancha al cambio de DataSource para aplicar columnas sin que cada
/// pantalla tenga que repetir la configuración después de Refrescar().
/// Los nombres de columna no se modifican: la lógica existente sigue
/// buscando "Id" u otras claves por nombre.
/// </summary>
internal static class EstiloGrilla
{
    private sealed class MarcaEstilo { }

    private static readonly Color Azul = Color.FromArgb(30, 64, 110);
    private static readonly Color AzulSeleccion = Color.FromArgb(203, 222, 246);
    private static readonly Color GrisClaro = Color.FromArgb(248, 250, 253);
    private static readonly Color BordeSuave = Color.FromArgb(221, 229, 239);
    private static readonly Color Texto = Color.FromArgb(42, 52, 67);
    private static readonly Color Verde = Color.FromArgb(24, 122, 76);
    private static readonly Color Rojo = Color.FromArgb(178, 52, 52);
    private static readonly Color Ambar = Color.FromArgb(158, 104, 12);
    private static readonly Font FuenteNegrita = new("Segoe UI", 9, FontStyle.Bold);

    internal static void Aplicar(DataGridView grilla)
    {
        if (grilla.Tag is MarcaEstilo) return;
        grilla.Tag = new MarcaEstilo();

        // Doble buffer reduce el parpadeo al recargar listas grandes.
        typeof(DataGridView).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic)
            ?.SetValue(grilla, true);

        grilla.AllowUserToAddRows = false;
        grilla.AllowUserToDeleteRows = false;
        grilla.AllowUserToResizeRows = false;
        grilla.RowHeadersVisible = false;
        grilla.ReadOnly = true;
        grilla.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        grilla.MultiSelect = false;
        grilla.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        grilla.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None;
        grilla.BackgroundColor = Color.White;
        grilla.GridColor = BordeSuave;
        grilla.BorderStyle = BorderStyle.None;
        grilla.EnableHeadersVisualStyles = false;
        grilla.ColumnHeadersHeight = 32;
        grilla.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        grilla.RowTemplate.Height = 28;

        grilla.DefaultCellStyle = new DataGridViewCellStyle
        {
            Font = new Font("Segoe UI", 9),
            ForeColor = Texto,
            BackColor = Color.White,
            SelectionBackColor = AzulSeleccion,
            SelectionForeColor = Azul,
            Alignment = DataGridViewContentAlignment.MiddleLeft,
            WrapMode = DataGridViewTriState.False,
            Padding = new Padding(6, 0, 6, 0)
        };
        grilla.AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle { BackColor = GrisClaro };
        grilla.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
        {
            BackColor = Azul,
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 9, FontStyle.Bold),
            Alignment = DataGridViewContentAlignment.MiddleLeft,
            WrapMode = DataGridViewTriState.False,
            Padding = new Padding(6, 0, 6, 0)
        };

        grilla.CellFormatting += FormatearCelda;
        grilla.DataSourceChanged += (_, _) => AplicarColumnas(grilla);
        AplicarColumnas(grilla);
    }

    private static void AplicarColumnas(DataGridView grilla)
    {
        foreach (DataGridViewColumn columna in grilla.Columns)
        {
            columna.SortMode = DataGridViewColumnSortMode.Automatic;
            // Las grillas de editor tienen encabezados escritos a mano ("Código", "Dto."): no se pisan.
            if (columna.HeaderText == columna.Name) columna.HeaderText = Etiqueta(columna.Name);
            columna.MinimumWidth = 70;
            columna.ToolTipText = "Ordenar por " + columna.HeaderText;

            string nombre = columna.Name;
            if (nombre is "Id" or "IdProducto" or "IdCliente" or "IdProveedor" or "CajaId" or "DepositoId")
            {
                columna.MinimumWidth = 55;
                columna.FillWeight = 10;
                columna.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            }
            else if (nombre.Contains("Fecha", StringComparison.OrdinalIgnoreCase)
                     || nombre.Contains("Vencimiento", StringComparison.OrdinalIgnoreCase))
            {
                columna.DefaultCellStyle.Format = "dd/MM/yyyy";
                columna.FillWeight = 90;
            }
            else if (nombre.Contains("Estado", StringComparison.OrdinalIgnoreCase))
            {
                columna.FillWeight = 90;
            }
            else if (EsMoneda(nombre))
            {
                columna.DefaultCellStyle.Format = "N2";
                columna.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                columna.FillWeight = 100;
            }
            else if (nombre is "Activo" or "Electronico")
            {
                columna.FillWeight = 70;
                columna.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            }
            else
            {
                columna.FillWeight = 130;
            }
        }
    }

    private static void FormatearCelda(object? sender, DataGridViewCellFormattingEventArgs e)
    {
        if (sender is not DataGridView grilla || e.RowIndex < 0 || e.ColumnIndex < 0) return;
        if (e.CellStyle is not { } estilo) return;
        string nombre = grilla.Columns[e.ColumnIndex].Name;
        var celda = grilla.Rows[e.RowIndex].Cells[e.ColumnIndex];

        if (e.Value is bool b)
        {
            e.Value = b ? "Sí" : "No";
            estilo.ForeColor = b ? Verde : Rojo;
            estilo.Alignment = DataGridViewContentAlignment.MiddleCenter;
        }

        string texto = e.Value?.ToString() ?? string.Empty;
        if (texto.Length > 45) celda.ToolTipText = texto;

        if (nombre.Contains("Estado", StringComparison.OrdinalIgnoreCase)
            || nombre is "Activo" or "Electronico")
        {
            if (texto.Contains("Anulad", StringComparison.OrdinalIgnoreCase)
                || texto.Contains("Rechazad", StringComparison.OrdinalIgnoreCase)
                || texto == "No")
                estilo.ForeColor = Rojo;
            else if (texto.Contains("Pagad", StringComparison.OrdinalIgnoreCase)
                     || texto.Contains("Aprob", StringComparison.OrdinalIgnoreCase)
                     || texto == "Sí")
                estilo.ForeColor = Verde;
            else if (texto.Contains("Pendiente", StringComparison.OrdinalIgnoreCase))
                estilo.ForeColor = Ambar;
            estilo.Font = FuenteNegrita;
        }

        if (nombre == "Stock" && e.Value is decimal stock
            && grilla.Rows[e.RowIndex].DataBoundItem is object entidad
            && entidad.GetType().GetProperty("StockMinimo")?.GetValue(entidad) is decimal minimo
            && stock < minimo)
        {
            estilo.ForeColor = Rojo;
            estilo.Font = FuenteNegrita;
            celda.ToolTipText = "Stock por debajo del mínimo (" + minimo.ToString("N2", CultureInfo.CurrentCulture) + ")";
        }

        if (e.Value is decimal valor && valor < 0m && EsMoneda(nombre))
            estilo.ForeColor = Rojo;
    }

    private static bool EsMoneda(string nombre) =>
        new[] { "Total", "Subtotal", "TotalIva", "Precio", "PrecioCompra", "PrecioVenta", "Costo",
                "Saldo", "Monto", "LimiteCredito", "Debito", "Credito", "Aplicado", "Importe" }
            .Any(n => nombre.Equals(n, StringComparison.OrdinalIgnoreCase)
                   || nombre.EndsWith(n, StringComparison.OrdinalIgnoreCase));

    private static string Etiqueta(string nombre)
    {
        if (string.IsNullOrEmpty(nombre)) return nombre;
        var texto = string.Concat(nombre.Select((c, i) =>
            i > 0 && char.IsUpper(c) ? " " + char.ToLowerInvariant(c) : char.ToLowerInvariant(c).ToString()));
        return char.ToUpperInvariant(texto[0]) + texto[1..];
    }
}
