using System.Text.Json;
using GestionPymes.Domain.Common;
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
    private const int VersionSnapshot = 1;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _archivo;
    private readonly object _cerrojo = new();

    private readonly MemoryRepository<Cliente> _clientes = new(porEmpresa: true);
    private readonly MemoryRepository<Proveedor> _proveedores = new(porEmpresa: true);
    private readonly MemoryRepository<Producto> _productos = new(porEmpresa: true);
    private readonly MemoryRepository<Factura> _facturas = new(porEmpresa: true);
    private readonly MemoryRepository<DocumentoComercial> _documentos = new(porEmpresa: true);
    private readonly MemoryRepository<Compra> _compras = new(porEmpresa: true);
    private readonly MemoryRepository<MovimientoStock> _movimientosStock = new(porEmpresa: true);
    private readonly MemoryRepository<MovimientoCuenta> _movimientosCuenta = new(porEmpresa: true);
    private readonly MemoryRepository<Usuario> _usuarios = new(porEmpresa: true);
    private readonly MemoryRepository<Empresa> _empresas = new();
    private readonly MemoryRepository<EmpresaConfig> _empresa = new(porEmpresa: true);
    private readonly MemoryRepository<Auditoria> _auditoria = new(porEmpresa: true);
    private readonly IRepository<Auditoria> _auditoriaSoloLectura;
    private readonly MemoryRepository<ComprobanteElectronico> _comprobantesFE = new(porEmpresa: true);
    private readonly MemoryRepository<Asiento> _asientos = new(porEmpresa: true);
    private readonly MemoryRepository<AplicacionCuenta> _aplicacionesCuenta = new(porEmpresa: true);
    private readonly MemoryRepository<Caja> _cajas = new(porEmpresa: true);
    private readonly MemoryRepository<MovimientoCaja> _movimientosCaja = new(porEmpresa: true);
    private readonly MemoryRepository<ArqueoCaja> _arqueosCaja = new(porEmpresa: true);
    private readonly MemoryRepository<CuentaBancaria> _cuentasBancarias = new(porEmpresa: true);
    private readonly MemoryRepository<Tarjeta> _tarjetas = new(porEmpresa: true);
    private readonly MemoryRepository<Deposito> _depositos = new(porEmpresa: true);
    private readonly MemoryRepository<Lote> _lotes = new(porEmpresa: true);
    private readonly MemoryRepository<Sucursal> _sucursales = new(porEmpresa: true);
    private readonly MemoryRepository<ConfiguracionBackup> _configuracionesBackup = new(porEmpresa: true);
    private readonly MemoryRepository<ReporteGuardado> _reportesGuardados = new(porEmpresa: true);

    public IRepository<Cliente> Clientes => _clientes;
    public IRepository<Proveedor> Proveedores => _proveedores;
    public IRepository<Producto> Productos => _productos;
    public IRepository<Factura> Facturas => _facturas;
    public IRepository<DocumentoComercial> Documentos => _documentos;
    public IRepository<Compra> Compras => _compras;
    public IRepository<MovimientoStock> MovimientosStock => _movimientosStock;
    public IRepository<MovimientoCuenta> MovimientosCuenta => _movimientosCuenta;
    public IRepository<Usuario> Usuarios => _usuarios;
    public IRepository<Empresa> Empresas => _empresas;
    public IRepository<EmpresaConfig> Empresa => _empresa;
    public IRepository<Auditoria> Auditoria => _auditoriaSoloLectura;
    public IRepository<ComprobanteElectronico> ComprobantesFE => _comprobantesFE;
    public IRepository<Asiento> Asientos => _asientos;
    public IRepository<AplicacionCuenta> AplicacionesCuenta => _aplicacionesCuenta;
    public IRepository<Caja> Cajas => _cajas;
    public IRepository<MovimientoCaja> MovimientosCaja => _movimientosCaja;
    public IRepository<ArqueoCaja> ArqueosCaja => _arqueosCaja;
    public IRepository<CuentaBancaria> CuentasBancarias => _cuentasBancarias;
    public IRepository<Tarjeta> Tarjetas => _tarjetas;
    public IRepository<Deposito> Depositos => _depositos;
    public IRepository<Lote> Lotes => _lotes;
    public IRepository<Sucursal> Sucursales => _sucursales;
    public IRepository<ConfiguracionBackup> ConfiguracionesBackup => _configuracionesBackup;
    public IRepository<ReporteGuardado> ReportesGuardados => _reportesGuardados;

    public string Archivo => _archivo;

    // La memoria es monoprocés: no hay nada que bloquear entre conexiones.
    public void BloquearNumeracion(string clave) { }

    public UnidadDeTrabajoMemoria(string? archivo = null)
    {
        _archivo = archivo ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "GestionPymes", "datos.json");
        _auditoriaSoloLectura = new AuditoriaSoloLecturaRepository(_auditoria);
        CargarOSembrar();
    }

    public void GuardarCambios()
    {
        lock (_cerrojo)
        {
            var datos = new Snapshot
            {
                Clientes = _clientes.ListarTodos().ToList(),
                Proveedores = _proveedores.ListarTodos().ToList(),
                Productos = _productos.ListarTodos().ToList(),
                Facturas = _facturas.ListarTodos().ToList(),
                Documentos = _documentos.ListarTodos().ToList(),
                Compras = _compras.ListarTodos().ToList(),
                MovimientosStock = _movimientosStock.ListarTodos().ToList(),
                MovimientosCuenta = _movimientosCuenta.ListarTodos().ToList(),
                Usuarios = _usuarios.ListarTodos().ToList(),
                Empresas = _empresas.Listar().ToList(),
                Empresa = _empresa.ListarTodos().ToList(),
                Auditoria = _auditoria.ListarTodos().ToList(),
                ComprobantesFE = _comprobantesFE.ListarTodos().ToList(),
                Asientos = _asientos.ListarTodos().ToList(),
                AplicacionesCuenta = _aplicacionesCuenta.ListarTodos().ToList(),
                Cajas = _cajas.ListarTodos().ToList(),
                MovimientosCaja = _movimientosCaja.ListarTodos().ToList(),
                ArqueosCaja = _arqueosCaja.ListarTodos().ToList(),
                CuentasBancarias = _cuentasBancarias.ListarTodos().ToList(),
                Tarjetas = _tarjetas.ListarTodos().ToList(),
                Depositos = _depositos.ListarTodos().ToList(),
                Lotes = _lotes.ListarTodos().ToList(),
                Sucursales = _sucursales.ListarTodos().ToList(),
                ConfiguracionesBackup = _configuracionesBackup.ListarTodos().ToList(),
                ReportesGuardados = _reportesGuardados.ListarTodos().ToList()
            };

            string? directorio = Path.GetDirectoryName(_archivo);
            if (!string.IsNullOrEmpty(directorio)) Directory.CreateDirectory(directorio);
            string temporal = _archivo + ".tmp";
            File.WriteAllText(temporal, JsonSerializer.Serialize(datos, JsonOptions));
            File.Move(temporal, _archivo, overwrite: true);
        }
    }

    /// <summary>Informativo: snapshot descartado por JSON corrupto o versión desconocida.</summary>
    public string? ErrorCarga { get; private set; }

    private void CargarOSembrar()
    {
        if (File.Exists(_archivo))
        {
            Snapshot? datos;
            try
            {
                datos = JsonSerializer.Deserialize<Snapshot>(File.ReadAllText(_archivo), JsonOptions);
                if (datos != null && datos.Version != VersionSnapshot)
                    throw new NotSupportedException(
                        $"Versión de snapshot {datos.Version}; esta aplicación entiende la {VersionSnapshot}.");
            }
            catch (Exception ex) when (ex is JsonException or IOException or NotSupportedException or FormatException)
            {
                string respaldo = _archivo + ".bak-" + DateTime.Now.ToString("yyyyMMddHHmmss");
                try { File.Copy(_archivo, respaldo, overwrite: false); } catch (IOException) { }
                ErrorCarga = "El archivo local estaba dañado o es de otra versión. " +
                             "Se guardó una copia en " + respaldo + " y se inició con datos nuevos.";
                datos = null;
            }
            if (datos != null)
            {
                _clientes.Cargar(datos.Clientes ?? new());
                _proveedores.Cargar(datos.Proveedores ?? new());
                _productos.Cargar(datos.Productos ?? new());
                _facturas.Cargar(datos.Facturas ?? new());
                _documentos.Cargar(datos.Documentos ?? new());
                _compras.Cargar(datos.Compras ?? new());
                _movimientosStock.Cargar(datos.MovimientosStock ?? new());
                _movimientosCuenta.Cargar(datos.MovimientosCuenta ?? new());
                _usuarios.Cargar(datos.Usuarios ?? new());
                _empresas.Cargar(datos.Empresas ?? new());
                _empresa.Cargar(datos.Empresa ?? new());
                _auditoria.Cargar(datos.Auditoria ?? new());
                _comprobantesFE.Cargar(datos.ComprobantesFE ?? new());
                _asientos.Cargar(datos.Asientos ?? new());
                _aplicacionesCuenta.Cargar(datos.AplicacionesCuenta ?? new());
                _cajas.Cargar(datos.Cajas ?? new());
                _movimientosCaja.Cargar(datos.MovimientosCaja ?? new());
                _arqueosCaja.Cargar(datos.ArqueosCaja ?? new());
                _cuentasBancarias.Cargar(datos.CuentasBancarias ?? new());
                _tarjetas.Cargar(datos.Tarjetas ?? new());
                _depositos.Cargar(datos.Depositos ?? new());
                _lotes.Cargar(datos.Lotes ?? new());
                _sucursales.Cargar(datos.Sucursales ?? new());
                _configuracionesBackup.Cargar(datos.ConfiguracionesBackup ?? new());
                _reportesGuardados.Cargar(datos.ReportesGuardados ?? new());
            }
        }

        if (!_empresas.Listar().Any(e => e.Id == ContextoEmpresa.Principal))
            _empresas.Cargar(new[]
            {
                new Empresa { Id = ContextoEmpresa.Principal, Nombre = "Empresa principal", Activa = true }
            });

        if (!_depositos.Listar().Any())
            _depositos.Agregar(new Deposito { Codigo = "PRINCIPAL", Nombre = "Depósito principal" });

        if (!_cajas.Listar().Any())
            _cajas.Agregar(new Caja { Nombre = "Caja principal" });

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
        public int Version { get; set; } = VersionSnapshot;
        public List<Cliente> Clientes { get; set; } = new();
        public List<Proveedor> Proveedores { get; set; } = new();
        public List<Producto> Productos { get; set; } = new();
        public List<Factura> Facturas { get; set; } = new();
        public List<DocumentoComercial> Documentos { get; set; } = new();
        public List<Compra> Compras { get; set; } = new();
        public List<MovimientoStock> MovimientosStock { get; set; } = new();
        public List<MovimientoCuenta> MovimientosCuenta { get; set; } = new();
        public List<Usuario> Usuarios { get; set; } = new();
        public List<Empresa> Empresas { get; set; } = new();
        public List<EmpresaConfig> Empresa { get; set; } = new();
        public List<Auditoria> Auditoria { get; set; } = new();
        public List<ComprobanteElectronico> ComprobantesFE { get; set; } = new();
        public List<Asiento> Asientos { get; set; } = new();
        public List<AplicacionCuenta> AplicacionesCuenta { get; set; } = new();
        public List<Caja> Cajas { get; set; } = new();
        public List<MovimientoCaja> MovimientosCaja { get; set; } = new();
        public List<ArqueoCaja> ArqueosCaja { get; set; } = new();
        public List<CuentaBancaria> CuentasBancarias { get; set; } = new();
        public List<Tarjeta> Tarjetas { get; set; } = new();
        public List<Deposito> Depositos { get; set; } = new();
        public List<Lote> Lotes { get; set; } = new();
        public List<Sucursal> Sucursales { get; set; } = new();
        public List<ConfiguracionBackup> ConfiguracionesBackup { get; set; } = new();
        public List<ReporteGuardado> ReportesGuardados { get; set; } = new();
    }
}
