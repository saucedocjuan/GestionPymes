using GestionPymes.Application.Abstractions;
using GestionPymes.Application.Authorization;
using GestionPymes.Application.Servicios;
using GestionPymes.Domain.Entities;
using GestionPymes.Domain.Repositories;
using GestionPymes.Infrastructure.Backup;
using GestionPymes.Infrastructure.Facturacion;

namespace GestionPymes.UI;

/// <summary>Composición manual de dependencias. Sin contenedores ni magia.</summary>
public sealed class ServiciosApp
{
    public IUnitOfWork UoW { get; }
    public SesionActual Sesion { get; }
    public IClock Reloj { get; }
    public AuthService Auth { get; }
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
    public AuditoriaService Auditoria { get; }
    public ConfiguracionService Configuracion { get; }
    public EmpresaService Empresas { get; }
    public FacturacionElectronicaService Electronica { get; }
    public ContabilidadService Contabilidad { get; }
    public TesoreriaService Tesoreria { get; }
    public SincronizacionService Sincronizacion { get; }
    public BackupService Backup { get; }
    public ActualizadorService Actualizador { get; }

    public ServiciosApp(IUnitOfWork uow, SesionActual sesion, IClock reloj, IPasswordHasher hasher,
        string? cadenaConexion = null)
    {
        UoW = uow;
        Sesion = sesion;
        Reloj = reloj;
        Auth = new AuthService(uow, sesion, reloj, hasher, sesion);
        Clientes = new ClienteService(uow, sesion, reloj);
        Proveedores = new ProveedorService(uow, sesion, reloj);
        Productos = new ProductoService(uow, sesion, reloj);
        Inventario = new InventarioService(uow, sesion, reloj);
        Contabilidad = new ContabilidadService(uow, sesion, reloj);
        Facturas = new FacturaService(uow, sesion, reloj, Contabilidad);
        Documentos = new DocumentosService(uow, sesion, reloj, Facturas);
        Mostrador = new MostradorService(uow, sesion, reloj, Facturas);
        Compras = new CompraService(uow, sesion, reloj, Contabilidad);
        Cuentas = new CuentaService(uow, sesion, reloj);
        Reportes = new ReportesService(uow, sesion, reloj);
        Busqueda = new BusquedaGlobalService(uow, sesion, reloj);
        Exportacion = new ExportacionService(uow, sesion, reloj);
        Importacion = new ImportacionService(uow, sesion, reloj, Clientes, Proveedores, Productos);
        Usuarios = new UsuarioService(uow, sesion, reloj, hasher);
        Auditoria = new AuditoriaService(uow, sesion, reloj);
        Configuracion = new ConfiguracionService(uow, sesion, reloj);
        Permisos.ConfigurarModulosActivos(Configuracion.LeerModulosActivos());
        Empresas = new EmpresaService(uow, sesion, reloj);

        var simulado = new FacturadorSimulado();
        var real = new AfipWsfeFacturador();
        IFacturadorElectronico facturador = new FacturadorSegunConfiguracion(simulado, real);
        Electronica = new FacturacionElectronicaService(uow, sesion, reloj, facturador);

        Tesoreria = new TesoreriaService(uow, sesion, reloj);
        Sincronizacion = new SincronizacionService(uow, sesion, reloj);

        IRespaldador? respaldador = string.IsNullOrWhiteSpace(cadenaConexion)
            ? null
            : new RespaldadorPostgres(cadenaConexion);
        Backup = new BackupService(uow, sesion, reloj, respaldador);
        Actualizador = new ActualizadorService(uow, sesion, reloj);
    }

    /// <summary>El modo simulado es el único permitido hasta configurar certificado AFIP.</summary>
    private sealed class FacturadorSegunConfiguracion(
        IFacturadorElectronico simulado,
        IFacturadorElectronico real) : IFacturadorElectronico
    {
        public Result Emitir(ComprobanteElectronico comprobante, EmpresaConfig empresa)
        {
            bool usarReal = empresa.ElectronicoActivo && !empresa.ElectronicoModoSimulado;
            if (usarReal && string.IsNullOrWhiteSpace(empresa.CertificadoPath))
                return Result.Fallo("El modo real requiere la ruta del certificado X.509 en Configuración.");
            return (usarReal ? real : simulado).Emitir(comprobante, empresa);
        }
    }
}
