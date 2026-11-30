using GestionPymes.Domain.Entities;

namespace GestionPymes.Domain.Repositories;

public interface IUnitOfWork
{
    IRepository<Cliente> Clientes { get; }
    IRepository<Proveedor> Proveedores { get; }
    IRepository<Producto> Productos { get; }
    IRepository<Factura> Facturas { get; }
    IRepository<DocumentoComercial> Documentos { get; }
    IRepository<Compra> Compras { get; }
    IRepository<MovimientoStock> MovimientosStock { get; }
    IRepository<MovimientoCuenta> MovimientosCuenta { get; }
    IRepository<Usuario> Usuarios { get; }
    IRepository<Empresa> Empresas { get; }
    IRepository<EmpresaConfig> Empresa { get; }
    IRepository<Auditoria> Auditoria { get; }
    IRepository<ComprobanteElectronico> ComprobantesFE { get; }
    IRepository<Asiento> Asientos { get; }
    IRepository<AplicacionCuenta> AplicacionesCuenta { get; }
    IRepository<Caja> Cajas { get; }
    IRepository<MovimientoCaja> MovimientosCaja { get; }
    IRepository<ArqueoCaja> ArqueosCaja { get; }
    IRepository<CuentaBancaria> CuentasBancarias { get; }
    IRepository<Tarjeta> Tarjetas { get; }
    IRepository<Deposito> Depositos { get; }
    IRepository<Lote> Lotes { get; }
    IRepository<Sucursal> Sucursales { get; }
    IRepository<ConfiguracionBackup> ConfiguracionesBackup { get; }
    IRepository<ReporteGuardado> ReportesGuardados { get; }

    /// <summary>Serializa operaciones de numeración. No-op en el almacenamiento local.</summary>
    void BloquearNumeracion(string clave);

    void GuardarCambios();

    /// <summary>Revierte lo hecho desde el último commit. No-op en almacenes sin transacciones.</summary>
    void DescartarCambios() { }
}
