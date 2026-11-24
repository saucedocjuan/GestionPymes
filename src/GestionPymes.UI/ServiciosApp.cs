using GestionPymes.Application.Abstractions;
using GestionPymes.Application.Servicios;
using GestionPymes.Domain.Repositories;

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
    public CompraService Compras { get; }
    public CuentaService Cuentas { get; }
    public ReportesService Reportes { get; }
    public UsuarioService Usuarios { get; }
    public ConfiguracionService Configuracion { get; }

    public ServiciosApp(IUnitOfWork uow, SesionActual sesion, IClock reloj, IPasswordHasher hasher)
    {
        UoW = uow;
        Sesion = sesion;
        Reloj = reloj;
        Auth = new AuthService(uow, sesion, reloj, hasher, sesion);
        Clientes = new ClienteService(uow, sesion, reloj);
        Proveedores = new ProveedorService(uow, sesion, reloj);
        Productos = new ProductoService(uow, sesion, reloj);
        Inventario = new InventarioService(uow, sesion, reloj);
        Facturas = new FacturaService(uow, sesion, reloj);
        Compras = new CompraService(uow, sesion, reloj);
        Cuentas = new CuentaService(uow, sesion, reloj);
        Reportes = new ReportesService(uow, sesion, reloj);
        Usuarios = new UsuarioService(uow, sesion, reloj, hasher);
        Configuracion = new ConfiguracionService(uow, sesion, reloj);
    }
}
