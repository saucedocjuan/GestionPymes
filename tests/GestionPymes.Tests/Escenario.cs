using System.Security.Cryptography;
using GestionPymes.Application.Abstractions;
using GestionPymes.Application.Servicios;
using GestionPymes.Domain;
using GestionPymes.Domain.Common;
using GestionPymes.Domain.Entities;
using GestionPymes.Infrastructure.Facturacion;
using GestionPymes.Infrastructure.Persistencia;
using GestionPymes.Infrastructure.Seguridad;

namespace GestionPymes.Tests;

internal sealed class RelojFijo : IClock
{
    public DateTime Ahora { get; set; } = new DateTime(2026, 11, 23, 10, 0, 0);
    public DateTime Hoy => Ahora.Date;
}

internal sealed class Escenario : IDisposable
{
    public UnidadDeTrabajoMemoria UoW { get; }
    public SesionActual Sesion { get; } = new();
    public RelojFijo Reloj { get; } = new();
    public PasswordHasher Hasher { get; } = new();

    public ClienteService Clientes { get; }
    public ProveedorService Proveedores { get; }
    public ProductoService Productos { get; }
    public InventarioService Inventario { get; }
    public FacturaService Facturas { get; }
    public DocumentosService Documentos { get; }
    public MostradorService Mostrador { get; }
    public CompraService Compras { get; }
    public CuentaService Cuentas { get; }
    public ReportesService Reportes { get; }
    public BusquedaGlobalService Busqueda { get; }
    public ExportacionService Exportacion { get; }
    public ImportacionService Importacion { get; }
    public UsuarioService Usuarios { get; }
    public ConfiguracionService Configuracion { get; }
    public EmpresaService Empresas { get; }
    public AuditoriaService Auditoria { get; }
    public AuthService Auth { get; }
    public FacturacionElectronicaService Electronica { get; }
    public ContabilidadService Contabilidad { get; }
    public TesoreriaService Tesoreria { get; }
    public BackupService Backup { get; }
    public SincronizacionService Sincronizacion { get; }

    public Escenario()
    {
        ContextoEmpresa.Restablecer();
        string archivo = Path.Combine(Path.GetTempPath(), "gp-v2-" + Guid.NewGuid().ToString("N") + ".json");
        UoW = new UnidadDeTrabajoMemoria(archivo);
        Clientes = new ClienteService(UoW, Sesion, Reloj);
        Proveedores = new ProveedorService(UoW, Sesion, Reloj);
        Productos = new ProductoService(UoW, Sesion, Reloj);
        Inventario = new InventarioService(UoW, Sesion, Reloj);
        Contabilidad = new ContabilidadService(UoW, Sesion, Reloj);
        Facturas = new FacturaService(UoW, Sesion, Reloj, Contabilidad);
        Documentos = new DocumentosService(UoW, Sesion, Reloj, Facturas);
        Mostrador = new MostradorService(UoW, Sesion, Reloj, Facturas);
        Compras = new CompraService(UoW, Sesion, Reloj, Contabilidad);
        Cuentas = new CuentaService(UoW, Sesion, Reloj);
        Reportes = new ReportesService(UoW, Sesion, Reloj);
        Busqueda = new BusquedaGlobalService(UoW, Sesion, Reloj);
        Exportacion = new ExportacionService(UoW, Sesion, Reloj);
        Importacion = new ImportacionService(UoW, Sesion, Reloj, Clientes, Proveedores, Productos);
        Usuarios = new UsuarioService(UoW, Sesion, Reloj, Hasher);
        Configuracion = new ConfiguracionService(UoW, Sesion, Reloj);
        Empresas = new EmpresaService(UoW, Sesion, Reloj);
        Auditoria = new AuditoriaService(UoW, Sesion, Reloj);
        Auth = new AuthService(UoW, Sesion, Reloj, Hasher, Sesion);
        Electronica = new FacturacionElectronicaService(UoW, Sesion, Reloj, new FacturadorSimulado());
        Tesoreria = new TesoreriaService(UoW, Sesion, Reloj);
        Backup = new BackupService(UoW, Sesion, Reloj);
        Sincronizacion = new SincronizacionService(UoW, Sesion, Reloj);
        Iniciar(Rol.Administrador);
    }

    public void Iniciar(Rol rol) => Sesion.Iniciar(new Usuario { Id = 1, Nombre = "QA", Rol = rol });

    public Cliente CrearCliente(string documento = "20-11111111-1")
    {
        var cliente = new Cliente { RazonSocial = "Cliente QA", Documento = documento };
        Assert.True(Clientes.Guardar(cliente));
        return cliente;
    }

    public Producto CrearProducto(decimal stock = 10m, decimal precio = 100m, decimal iva = 21m)
    {
        var producto = new Producto { Codigo = "QA-" + Guid.NewGuid().ToString("N")[..6], Nombre = "Producto QA", Stock = stock, PrecioVenta = precio, PrecioCompra = precio / 2m, AlicuotaIva = iva };
        Assert.True(Productos.Guardar(producto));
        return producto;
    }

    public Factura CrearFactura(Cliente cliente, Producto producto, decimal cantidad = 2m)
    {
        var factura = new Factura { ClienteId = cliente.Id, ClienteNombre = cliente.RazonSocial, Fecha = Reloj.Hoy };
        factura.Items.Add(new FacturaItem
        {
            ProductoId = producto.Id, Codigo = producto.Codigo, Descripcion = producto.Nombre,
            Cantidad = cantidad, PrecioUnitario = producto.PrecioVenta, AlicuotaIva = producto.AlicuotaIva
        });
        Assert.True(Facturas.Crear(factura, cliente.RazonSocial));
        return factura;
    }

    public static string HashLegacy(string password, string salt)
    {
        byte[] sal = Convert.FromHexString(salt);
        using var pbkdf2 = new Rfc2898DeriveBytes(password, sal, 100_000, HashAlgorithmName.SHA256);
        return Convert.ToHexString(pbkdf2.GetBytes(32)).ToLowerInvariant();
    }

    public void Dispose()
    {
        ContextoEmpresa.Restablecer();
        try { File.Delete(UoW.Archivo); } catch (IOException) { }
    }
}
