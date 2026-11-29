using System.Globalization;
using System.Reflection;
using System.Windows.Forms;
using GestionPymes.Application.Abstractions;
using GestionPymes.Application.Authorization;
using GestionPymes.Domain;
using GestionPymes.Domain.Common;
using GestionPymes.Domain.Entities;
using GestionPymes.Domain.Repositories;

namespace GestionPymes.UI;

/// <summary>ABM genérico y declarativo. La validación y los permisos viven en la capa de aplicación.</summary>
public sealed class CrudControl<T> : UserControl where T : Entity, new()
{
    private readonly Func<IReadOnlyList<T>> _listar;
    private readonly Func<T, Result> _guardar;
    private readonly Func<int, Result> _eliminar;
    private readonly Modulo _modulo;
    private readonly ICurrentUser _usuario;
    private readonly string[] _ocultos;
    private readonly Dictionary<string, string[]> _opciones = new();
    private readonly Func<T, IReadOnlySet<string>>? _soloLectura;

    private readonly DataGridView _grid = new() { ReadOnly = true, AutoGenerateColumns = true, AllowUserToAddRows = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect };
    private readonly TableLayoutPanel _campos = new() { ColumnCount = 2, Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(8) };
    private readonly Dictionary<string, Control> _controles = new();
    private readonly Dictionary<string, PropertyInfo> _propiedades = new();
    private readonly Button _nuevo = new() { Text = "Nuevo" };
    private readonly Button _botonGuardar = new() { Text = "Guardar" };
    private readonly Button _botonEliminar = new() { Text = "Eliminar" };
    private int _idActual;

    private CrudControl(Func<IReadOnlyList<T>> listar, Func<T, Result> guardar, Func<int, Result> eliminar,
        Modulo modulo, ICurrentUser usuario, string[] ocultos, Dictionary<string, string[]>? opciones,
        Func<T, IReadOnlySet<string>>? soloLectura)
    {
        _listar = listar;
        _guardar = guardar;
        _eliminar = eliminar;
        _modulo = modulo;
        _usuario = usuario;
        _ocultos = ocultos;
        _opciones = opciones ?? new();
        _soloLectura = soloLectura;

        var titulo = new Label
        {
            Text = typeof(T).Name, Dock = DockStyle.Top, Height = 40,
            Font = new Font("Segoe UI", 15, FontStyle.Bold), ForeColor = Color.FromArgb(30, 64, 110),
            Padding = new Padding(8, 6, 0, 0)
        };
        var acciones = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44, Padding = new Padding(8, 4, 8, 4), FlowDirection = FlowDirection.LeftToRight };
        acciones.Controls.AddRange(new Control[] { _nuevo, _botonGuardar, _botonEliminar });
        foreach (var boton in new[] { _nuevo, _botonGuardar, _botonEliminar })
        {
            boton.Width = 100;
            boton.Height = 30;
            boton.FlatStyle = FlatStyle.Flat;
            boton.BackColor = Color.White;
        }
        _botonGuardar.BackColor = Color.FromArgb(35, 90, 160);
        _botonGuardar.ForeColor = Color.White;
        _botonGuardar.FlatAppearance.BorderSize = 0;
        _botonEliminar.ForeColor = Color.FromArgb(170, 50, 50);

        var inferior = new Panel { Dock = DockStyle.Bottom, Height = 280, BackColor = Color.White, BorderStyle = BorderStyle.FixedSingle };
        inferior.Controls.Add(_campos);
        inferior.Controls.Add(acciones);
        acciones.BringToFront();

        _grid.Dock = DockStyle.Fill;
        _grid.BackgroundColor = Color.White;
        _grid.BorderStyle = BorderStyle.None;
        _grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex < 0 || e.RowIndex >= _grid.Rows.Count) return;
            if (_grid.Rows[e.RowIndex].DataBoundItem is not T entidad) return;
            Cargar(entidad);
        };

        var cuerpo = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 4, 10, 8), BackColor = Color.Transparent };
        cuerpo.Controls.Add(_grid);
        Controls.Add(cuerpo);
        Controls.Add(inferior);
        Controls.Add(titulo);

        ConstruirCampos();
        _nuevo.Click += (_, _) => Limpiar();
        _botonGuardar.Click += (_, _) => Guardar();
        _botonEliminar.Click += (_, _) => Eliminar();
        ActualizarPermisos();
        EstiloGrilla.Aplicar(_grid);
        Refrescar();
    }

    public static CrudControl<Cliente> ParaClientes(ServiciosApp app) => new(
        () => app.Clientes.Listar(),
        c => app.Clientes.Guardar(c),
        id => app.Clientes.Eliminar(id),
        Modulo.Clientes, app.Sesion,
        new[] { nameof(Cliente.Id) },
        new Dictionary<string, string[]>
        {
            [nameof(Cliente.CondicionIva)] = new[] { "Consumidor Final", "Responsable Inscripto", "Monotributista", "Exento" }
        }, null);

    public static CrudControl<Proveedor> ParaProveedores(ServiciosApp app) => new(
        () => app.Proveedores.Listar(),
        p => app.Proveedores.Guardar(p),
        id => app.Proveedores.Eliminar(id),
        Modulo.Proveedores, app.Sesion,
        new[] { nameof(Proveedor.Id) }, null, null);

    public static CrudControl<Producto> ParaProductos(ServiciosApp app) => new(
        () => app.Productos.Listar(),
        p => app.Productos.Guardar(p),
        id => app.Productos.Eliminar(id),
        Modulo.Productos, app.Sesion,
        new[] { nameof(Producto.Id) }, null,
        p => p.Id > 0 ? new HashSet<string> { nameof(Producto.Stock) } : new HashSet<string>());

    private void ConstruirCampos()
    {
        var props = typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.CanWrite && !_ocultos.Contains(p.Name))
            .OrderBy(p => p.MetadataToken).ToList();

        _campos.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 140));
        _campos.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < props.Count; i++)
        {
            var prop = props[i];
            _propiedades[prop.Name] = prop;
            _campos.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            _campos.Controls.Add(new Label
            {
                Text = Etiqueta(prop.Name), Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI", 9)
            }, 0, i);
            _campos.Controls.Add(CrearControl(prop), 1, i);
        }
    }

    private Control CrearControl(PropertyInfo prop)
    {
        Control control;
        var tipo = Nullable.GetUnderlyingType(prop.PropertyType) ?? prop.PropertyType;

        if (tipo == typeof(bool))
            control = new CheckBox { Dock = DockStyle.Left, Width = 24 };
        else if (tipo.IsEnum)
            control = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, DataSource = Enum.GetValues(tipo), Dock = DockStyle.Fill };
        else if (_opciones.TryGetValue(prop.Name, out var valores))
            control = new ComboBox { DropDownStyle = ComboBoxStyle.DropDown, AutoCompleteMode = AutoCompleteMode.SuggestAppend, AutoCompleteSource = AutoCompleteSource.ListItems };
        else if (tipo == typeof(decimal) || tipo == typeof(int))
            control = new NumericUpDown
            {
                Dock = DockStyle.Fill, DecimalPlaces = tipo == typeof(int) ? 0 : 2,
                Minimum = -1_000_000_000m, Maximum = 1_000_000_000m,
                ThousandsSeparator = tipo == typeof(decimal)
            };
        else
            control = prop.Name.Contains("Observaciones") || prop.Name.Contains("Descripcion")
                ? new TextBox { Dock = DockStyle.Fill, Multiline = true }
                : new TextBox { Dock = DockStyle.Fill };

        if (control is ComboBox combo && _opciones.TryGetValue(prop.Name, out var opciones))
            combo.Items.AddRange(opciones);

        control.Font = new Font("Segoe UI", 9);
        _controles[prop.Name] = control;
        return control;
    }

    private void Refrescar()
    {
        try { _grid.DataSource = null; _grid.DataSource = _listar(); }
        catch (Exception ex) { Mostrar(ex); }
    }

    private void Limpiar()
    {
        _idActual = 0;
        foreach (var entry in _propiedades)
            Asignar(entry.Value, entry.Value.PropertyType == typeof(bool) ? (object)false
                : entry.Value.PropertyType == typeof(decimal) || entry.Value.PropertyType == typeof(int) ? 0m
                : entry.Value.PropertyType.IsEnum ? Enum.GetValues(entry.Value.PropertyType).GetValue(0)!
                : string.Empty);
        AplicarSoloLectura(new T());
    }

    private void Cargar(T entidad)
    {
        _idActual = entidad.Id;
        foreach (var entry in _propiedades)
            Asignar(entry.Value, entry.Value.GetValue(entidad) ?? string.Empty);
        AplicarSoloLectura(entidad);
    }

    private void Asignar(PropertyInfo prop, object valor)
    {
        var control = _controles[prop.Name];
        switch (control)
        {
            case CheckBox cb:
                cb.Checked = valor is bool b && b;
                break;
            case ComboBox combo:
                if (_opciones.ContainsKey(prop.Name)) combo.Text = Convert.ToString(valor) ?? string.Empty;
                else combo.SelectedItem = valor;
                break;
            case NumericUpDown num:
                decimal d = Convert.ToDecimal(valor, CultureInfo.InvariantCulture);
                num.Value = Math.Min(Math.Max(d, num.Minimum), num.Maximum);
                break;
            case TextBox caja:
                caja.Text = Convert.ToString(valor, CultureInfo.InvariantCulture) ?? string.Empty;
                break;
        }
    }

    private void AplicarSoloLectura(T entidad)
    {
        var bloqueados = _soloLectura?.Invoke(entidad) ?? new HashSet<string>();
        foreach (var entry in _controles)
            entry.Value.Enabled = !bloqueados.Contains(entry.Key);
    }

    private void Guardar()
    {
        var entidad = new T { Id = _idActual };
        foreach (var entry in _propiedades)
        {
            if (!_controles[entry.Key].Enabled) continue;
            if (!Leer(entry.Value, entidad, out string error))
            {
                MessageBox.Show(error, "Valor inválido", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
        }
        var resultado = _guardar(entidad);
        if (!resultado)
        {
            MessageBox.Show(resultado.Error, "No se pudo guardar", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        Refrescar();
        Limpiar();
    }

    private bool Leer(PropertyInfo prop, T entidad, out string error)
    {
        error = string.Empty;
        try
        {
            var control = _controles[prop.Name];
            var tipo = Nullable.GetUnderlyingType(prop.PropertyType) ?? prop.PropertyType;
            object? valor = control switch
            {
                CheckBox cb => cb.Checked,
                ComboBox combo when _opciones.ContainsKey(prop.Name) => combo.Text.Trim(),
                ComboBox combo => combo.SelectedItem,
                NumericUpDown num => Convert.ChangeType(num.Value, tipo, CultureInfo.InvariantCulture),
                TextBox caja => caja.Text.Trim(),
                _ => null
            };
            if (valor == null) { error = $"Revisá el valor de {Etiqueta(prop.Name)}."; return false; }
            if (tipo == typeof(string)) valor = Convert.ToString(valor, CultureInfo.InvariantCulture) ?? string.Empty;
            else valor = Convert.ChangeType(valor, tipo, CultureInfo.InvariantCulture);
            prop.SetValue(entidad, valor);
            return true;
        }
        catch (Exception ex)
        {
            error = $"{Etiqueta(prop.Name)}: {ex.Message}";
            return false;
        }
    }

    private void Eliminar()
    {
        if (_idActual == 0)
        {
            MessageBox.Show("Seleccione un registro de la lista.", "Eliminar", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (MessageBox.Show("¿Eliminar el registro seleccionado?", "Confirmar", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        var resultado = _eliminar(_idActual);
        if (!resultado) MessageBox.Show(resultado.Error, "No se pudo eliminar", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        Limpiar();
        Refrescar();
    }

    private void ActualizarPermisos()
    {
        _nuevo.Enabled = Permisos.Puede(_usuario.Rol, _modulo, Accion.Crear);
        _botonGuardar.Enabled = Permisos.Puede(_usuario.Rol, _modulo, Accion.Editar);
        _botonEliminar.Enabled = Permisos.Puede(_usuario.Rol, _modulo, Accion.Eliminar);
    }

    private static string Etiqueta(string nombre)
    {
        var texto = string.Concat(nombre.Select((c, i) =>
            i > 0 && char.IsUpper(c) ? " " + char.ToLowerInvariant(c) : char.ToLowerInvariant(c).ToString()));
        return char.ToUpperInvariant(texto[0]) + texto[1..];
    }

    private static void Mostrar(Exception ex) =>
        MessageBox.Show(ex.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
}
