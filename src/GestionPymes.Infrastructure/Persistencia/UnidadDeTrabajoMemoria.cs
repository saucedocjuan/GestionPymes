using System.Text.Json;
using GestionPymes.Domain.Entities;
using GestionPymes.Domain.Repositories;
using GestionPymes.Infrastructure.Seguridad;

namespace GestionPymes.Infrastructure.Persistencia;

/// <summary>
/// Unidad de trabajo local basada en memoria con snapshot JSON.
/// Es andamiaje para tener la aplicación funcional; el esquema PostgreSQL se diseña al final.
/// </summary>
public sealed class UnidadDeTrabajoMemoria : IUnitOfWork
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _archivo;
    private readonly object _cerrojo = new();

    private readonly MemoryRepository<Cliente> _clientes = new();
    private readonly MemoryRepository<Proveedor> _proveedores = new();
    private readonly MemoryRepository<Producto> _productos = new();
    private readonly MemoryRepository<Factura> _facturas = new();
    private readonly MemoryRepository<Compra> _compras = new();
    private readonly MemoryRepository<MovimientoStock> _movimientosStock = new();
    private readonly MemoryRepository<MovimientoCuenta> _movimientosCuenta = new();
    private readonly MemoryRepository<Usuario> _usuarios = new();
    private readonly MemoryRepository<EmpresaConfig> _empresa = new();
    private readonly MemoryRepository<Auditoria> _auditoria = new();

    public IRepository<Cliente> Clientes => _clientes;
    public IRepository<Proveedor> Proveedores => _proveedores;
    public IRepository<Producto> Productos => _productos;
    public IRepository<Factura> Facturas => _facturas;
    public IRepository<Compra> Compras => _compras;
    public IRepository<MovimientoStock> MovimientosStock => _movimientosStock;
    public IRepository<MovimientoCuenta> MovimientosCuenta => _movimientosCuenta;
    public IRepository<Usuario> Usuarios => _usuarios;
    public IRepository<EmpresaConfig> Empresa => _empresa;
    public IRepository<Auditoria> Auditoria => _auditoria;

    public string Archivo => _archivo;

    // La memoria es monoprocés: no hay nada que bloquear entre conexiones.
    public void BloquearNumeracion(string clave) { }

    public UnidadDeTrabajoMemoria(string? archivo = null)
    {
        _archivo = archivo ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "GestionPymes", "datos.json");
        CargarOSembrar();
    }

    public void GuardarCambios()
    {
        lock (_cerrojo)
        {
            var datos = new Snapshot
            {
                Clientes = _clientes.Listar().ToList(),
                Proveedores = _proveedores.Listar().ToList(),
                Productos = _productos.Listar().ToList(),
                Facturas = _facturas.Listar().ToList(),
                Compras = _compras.Listar().ToList(),
                MovimientosStock = _movimientosStock.Listar().ToList(),
                MovimientosCuenta = _movimientosCuenta.Listar().ToList(),
                Usuarios = _usuarios.Listar().ToList(),
                Empresa = _empresa.Listar().ToList(),
                Auditoria = _auditoria.Listar().ToList()
            };

            string? directorio = Path.GetDirectoryName(_archivo);
            if (!string.IsNullOrEmpty(directorio)) Directory.CreateDirectory(directorio);
            string temporal = _archivo + ".tmp";
            File.WriteAllText(temporal, JsonSerializer.Serialize(datos, JsonOptions));
            File.Move(temporal, _archivo, overwrite: true);
        }
    }

    private void CargarOSembrar()
    {
        if (File.Exists(_archivo))
        {
            var datos = JsonSerializer.Deserialize<Snapshot>(File.ReadAllText(_archivo), JsonOptions);
            if (datos != null)
            {
                _clientes.Cargar(datos.Clientes ?? new());
                _proveedores.Cargar(datos.Proveedores ?? new());
                _productos.Cargar(datos.Productos ?? new());
                _facturas.Cargar(datos.Facturas ?? new());
                _compras.Cargar(datos.Compras ?? new());
                _movimientosStock.Cargar(datos.MovimientosStock ?? new());
                _movimientosCuenta.Cargar(datos.MovimientosCuenta ?? new());
                _usuarios.Cargar(datos.Usuarios ?? new());
                _empresa.Cargar(datos.Empresa ?? new());
                _auditoria.Cargar(datos.Auditoria ?? new());
            }
        }

        if (!_empresa.Listar().Any())
            _empresa.Agregar(new EmpresaConfig());

        if (!_usuarios.Listar().Any())
        {
            var hasher = new PasswordHasher();
            var (salt, hash) = hasher.Crear("Admin1234!");
            _usuarios.Agregar(new Usuario
            {
                NombreUsuario = "admin",
                Nombre = "Administrador",
                Rol = Domain.Rol.Administrador,
                Salt = salt,
                PasswordHash = hash,
                Activo = true,
                DebeCambiarPassword = true
            });
        }

        GuardarCambios();
    }

    private sealed class Snapshot
    {
        public List<Cliente> Clientes { get; set; } = new();
        public List<Proveedor> Proveedores { get; set; } = new();
        public List<Producto> Productos { get; set; } = new();
        public List<Factura> Facturas { get; set; } = new();
        public List<Compra> Compras { get; set; } = new();
        public List<MovimientoStock> MovimientosStock { get; set; } = new();
        public List<MovimientoCuenta> MovimientosCuenta { get; set; } = new();
        public List<Usuario> Usuarios { get; set; } = new();
        public List<EmpresaConfig> Empresa { get; set; } = new();
        public List<Auditoria> Auditoria { get; set; } = new();
    }
}
