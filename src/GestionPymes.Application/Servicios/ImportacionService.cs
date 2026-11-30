using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using GestionPymes.Application.Abstractions;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;
using GestionPymes.Domain.Repositories;

namespace GestionPymes.Application.Servicios;

/// <summary>
/// Importadores de CSV y XLSX para los maestros principales. Lee con BCL, valida
/// cabeceras y delega el alta en los servicios de dominio: no escribe repositorios
/// directamente, así que conserva duplicados, auditoría y permisos.
/// </summary>
public sealed class ImportacionService : ServicioBase
{
    public sealed class TablaLeida
    {
        public IReadOnlyList<string> Cabeceras { get; set; } = Array.Empty<string>();
        public IReadOnlyList<Dictionary<string, string>> Filas { get; set; } =
            Array.Empty<Dictionary<string, string>>();
        public IReadOnlyList<string> Errores { get; set; } = Array.Empty<string>();
    }

    public sealed class Informe
    {
        public int Leidas { get; set; }
        public int Importadas { get; set; }
        public IReadOnlyList<string> Errores { get; set; } = Array.Empty<string>();
    }

    private static readonly Modulo[] Modulos = { Modulo.Clientes, Modulo.Proveedores, Modulo.Productos };

    private readonly ClienteService _clientes;
    private readonly ProveedorService _proveedores;
    private readonly ProductoService _productos;

    public ImportacionService(IUnitOfWork uow, ICurrentUser usuario, IClock reloj,
        ClienteService? clientes = null, ProveedorService? proveedores = null,
        ProductoService? productos = null) : base(uow, usuario, reloj)
    {
        _clientes = clientes ?? new ClienteService(uow, usuario, reloj);
        _proveedores = proveedores ?? new ProveedorService(uow, usuario, reloj);
        _productos = productos ?? new ProductoService(uow, usuario, reloj);
    }

    public static IReadOnlyList<Modulo> ModulosSoportados => Modulos;

    public TablaLeida Leer(string archivo)
    {
        if (string.IsNullOrWhiteSpace(archivo) || !File.Exists(archivo))
            return new TablaLeida { Errores = new[] { "El archivo no existe." } };
        try
        {
            string extension = Path.GetExtension(archivo).ToLowerInvariant();
            return extension switch
            {
                ".csv" => LeerCsv(archivo),
                ".xlsx" => LeerXlsx(archivo),
                _ => new TablaLeida { Errores = new[] { "Formato no soportado. Use .csv o .xlsx." } }
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return new TablaLeida { Errores = new[] { "No se pudo leer el archivo." } };
        }
    }

    public Informe Importar(string archivo, Modulo modulo)
    {
        var autorizacion = Autorizar(modulo, Accion.Crear);
        if (!autorizacion) return new Informe { Errores = new[] { autorizacion.Error ?? "Acceso denegado." } };
        if (!Modulos.Contains(modulo))
            return new Informe { Errores = new[] { "El módulo seleccionado no tiene importador." } };

        var tabla = Leer(archivo);
        if (tabla.Errores.Count > 0) return new Informe { Errores = tabla.Errores };
        if (tabla.Cabeceras.Count == 0) return new Informe { Errores = new[] { "El archivo está vacío." } };

        var errores = new List<string>();
        int importadas = 0;
        for (int i = 0; i < tabla.Filas.Count; i++)
        {
            var fila = tabla.Filas[i];
            string valor = Campo(fila, "Razón social", "RazonSocial", "Nombre") ??
                           Campo(fila, "Código", "Codigo") ?? string.Empty;
            if (valor.Length == 0) continue; // fila vacía: no cuenta como error

            Result resultado = modulo switch
            {
                Modulo.Clientes => _clientes.Guardar(new Cliente
                {
                    RazonSocial = Campo(fila, "Razón social", "RazonSocial", "Nombre") ?? string.Empty,
                    Documento = Campo(fila, "Documento", "CUIT", "DNI") ?? string.Empty,
                    Telefono = Campo(fila, "Teléfono", "Telefono") ?? string.Empty,
                    Email = Campo(fila, "Email", "Correo") ?? string.Empty,
                    CondicionIva = Campo(fila, "Condición IVA", "CondicionIva") ?? "Consumidor Final",
                    LimiteCredito = Decimal(Campo(fila, "Límite", "Limite", "LimiteCredito")),
                    Activo = Bool(fila)
                }),
                Modulo.Proveedores => _proveedores.Guardar(new Proveedor
                {
                    RazonSocial = Campo(fila, "Razón social", "RazonSocial", "Nombre") ?? string.Empty,
                    Documento = Campo(fila, "Documento", "CUIT") ?? string.Empty,
                    Telefono = Campo(fila, "Teléfono", "Telefono") ?? string.Empty,
                    Email = Campo(fila, "Email", "Correo") ?? string.Empty,
                    Activo = Bool(fila)
                }),
                Modulo.Productos => _productos.Guardar(new Producto
                {
                    Codigo = Campo(fila, "Código", "Codigo") ?? string.Empty,
                    Nombre = Campo(fila, "Nombre", "Descripción", "Descripcion") ?? string.Empty,
                    Descripcion = Campo(fila, "Descripción", "Descripcion") ?? string.Empty,
                    PrecioCompra = Decimal(Campo(fila, "Precio compra", "PrecioCompra")),
                    PrecioVenta = Decimal(Campo(fila, "Precio venta", "PrecioVenta")),
                    Stock = Decimal(Campo(fila, "Stock")),
                    StockMinimo = Decimal(Campo(fila, "Mínimo", "Minimo", "StockMinimo")),
                    AlicuotaIva = Decimal(Campo(fila, "IVA", "AlicuotaIva")),
                    Activo = Bool(fila)
                }),
                _ => Result.Fallo("Módulo no soportado.")
            };
            if (resultado) importadas++;
            else errores.Add($"Fila {i + 2}: {resultado.Error}");
        }

        return new Informe { Leidas = tabla.Filas.Count, Importadas = importadas, Errores = errores };
    }

    private static string? Campo(Dictionary<string, string> fila, params string[] nombres)
    {
        foreach (string nombre in nombres)
            if (fila.TryGetValue(nombre, out string? valor) && !string.IsNullOrWhiteSpace(valor))
                return valor.Trim();
        return null;
    }

    private static decimal Decimal(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor)) return 0m;
        string texto = valor.Trim().Replace(",", ".");
        return decimal.TryParse(texto, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal numero)
            ? numero : 0m;
    }

    private static bool Bool(Dictionary<string, string> fila)
    {
        string? valor = Campo(fila, "Activo");
        if (valor == null) return true;
        return !valor.Equals("no", StringComparison.OrdinalIgnoreCase)
            && valor != "0" && !valor.Equals("false", StringComparison.OrdinalIgnoreCase);
    }

    private static TablaLeida LeerCsv(string archivo)
    {
        var lineas = File.ReadAllLines(archivo, Encoding.UTF8);
        if (lineas.Length == 0) return new TablaLeida();
        var tablas = lineas.Select(DividirCsv).ToList();
        var cabeceras = tablas[0];
        return Armar(cabeceras, tablas.Skip(1).Select(f =>
            (IReadOnlyDictionary<string, string>)cabeceras
                .Select((n, i) => (n, v: i < f.Count ? f[i] : string.Empty))
                .Where(c => !string.IsNullOrWhiteSpace(c.n))
                .ToDictionary(c => c.n.Trim(), c => c.v, StringComparer.OrdinalIgnoreCase)));
    }

    private static List<string> DividirCsv(string linea)
    {
        var campos = new List<string>();
        var actual = new StringBuilder();
        bool entreComillas = false;
        for (int i = 0; i < linea.Length; i++)
        {
            char c = linea[i];
            if (c == '"')
            {
                if (entreComillas && i + 1 < linea.Length && linea[i + 1] == '"')
                {
                    actual.Append('"');
                    i++;
                }
                else entreComillas = !entreComillas;
            }
            else if (c == ',' && !entreComillas)
            {
                campos.Add(actual.ToString().Trim());
                actual.Clear();
            }
            else actual.Append(c);
        }
        campos.Add(actual.ToString().Trim());
        return campos;
    }

    private static TablaLeida LeerXlsx(string archivo)
    {
        using var flujo = File.OpenRead(archivo);
        using var zip = new ZipArchive(flujo, ZipArchiveMode.Read);
        var entrada = zip.GetEntry("xl/worksheets/sheet1.xml")
            ?? throw new InvalidDataException("El XLSX no tiene una hoja 1.");
        using var lector = new StreamReader(entrada.Open(), Encoding.UTF8);
        var documento = XDocument.Parse(lector.ReadToEnd());
        XNamespace ns = documento.Root!.Name.Namespace;

        var compartidos = new List<string>();
        var entradaShared = zip.GetEntry("xl/sharedStrings.xml");
        if (entradaShared != null)
        {
            using var lectorShared = new StreamReader(entradaShared.Open(), Encoding.UTF8);
            var xmlShared = XDocument.Parse(lectorShared.ReadToEnd());
            compartidos = xmlShared.Descendants(ns + "si")
                .Select(s => string.Concat(s.Descendants(ns + "t").Select(t => t.Value))).ToList();
        }

        var filas = documento.Descendants(ns + "row")
            .Select(fila => fila.Descendants(ns + "c")
                .ToDictionary(c => IndiceColumna((string?)c.Attribute("r") ?? string.Empty),
                    c => ValorCelda(c, ns, compartidos)))
            .ToList();
        if (filas.Count == 0) return new TablaLeida();

        int columnas = filas.Max(f => f.Count == 0 ? 0 : f.Keys.Max()) + 1;
        var cabeceras = Enumerable.Range(0, columnas)
            .Select(i => filas[0].TryGetValue(i, out string? v) ? v : string.Empty).ToList();
        var datos = filas.Skip(1)
            .Select(f => cabeceras.Select((nombre, i) => (nombre, valor: f.TryGetValue(i, out string? v) ? v : string.Empty))
                .Where(c => !string.IsNullOrWhiteSpace(c.nombre))
                .ToDictionary(c => c.nombre, c => c.valor))
            .ToList();
        return Armar(cabeceras, datos);
    }

    private static string ValorCelda(XElement celda, XNamespace ns, IReadOnlyList<string> compartidos)
    {
        string tipo = (string?)celda.Attribute("t") ?? string.Empty;
        if (tipo == "inlineStr")
            return string.Concat(celda.Descendants(ns + "t").Select(t => t.Value));
        string? valor = celda.Element(ns + "v")?.Value;
        if (valor == null) return string.Empty;
        if (tipo == "s" && int.TryParse(valor, out int indice) && indice >= 0 && indice < compartidos.Count)
            return compartidos[indice];
        return valor;
    }

    private static int IndiceColumna(string referencia)
    {
        int indice = 0;
        foreach (char c in referencia.TakeWhile(ch => char.IsLetter(ch)))
            indice = indice * 26 + (char.ToUpperInvariant(c) - 'A' + 1);
        return indice - 1;
    }

    private static TablaLeida Armar(IReadOnlyList<string> cabeceras,
        IEnumerable<IReadOnlyDictionary<string, string>> filas)
    {
        var nombres = cabeceras.Select(c => c.Trim()).Where(c => c.Length > 0).ToList();
        var datos = filas.Select(f => nombres.ToDictionary(
            n => n, n => f.TryGetValue(n, out string? v) ? v : string.Empty, StringComparer.OrdinalIgnoreCase))
            .ToList();
        return new TablaLeida { Cabeceras = nombres, Filas = datos };
    }
}
