namespace GestionPymes.Domain;

public enum Rol
{
    Administrador,
    Vendedor,
    Almacenero,
    Consulta
}

public enum TipoCuenta
{
    Cliente,
    Proveedor
}

public enum TipoMovimientoStock
{
    Entrada,
    Salida,
    Ajuste
}

public enum EstadoComprobante
{
    Pendiente,
    Pagada,
    Anulada
}

public enum Modulo
{
    Inicio,
    Clientes,
    Proveedores,
    Productos,
    Inventario,
    Facturacion,
    Compras,
    Cuentas,
    Reportes,
    Usuarios,
    Configuracion,
    Contabilidad,
    Tesoreria,
    Sucursales,
    Actualizaciones,
    // Permiso propio para el visor de auditoría; no se comparte con Usuarios.
    Auditoria,
    // Claves de activación independientes para los menús que antes compartían
    // permiso con Facturación y Reportes. Las acciones siguen autorizándose
    // con los módulos de negocio correspondientes.
    Electronica,
    ReportesAvanzados
}

public enum Accion
{
    Leer,
    Crear,
    Editar,
    Eliminar,
    // Se agrega al final para no cambiar los valores numéricos existentes.
    // Anular revierte un comprobante sin borrarlo; Aprobar autoriza las
    // operaciones sensibles (por ejemplo, anular un comprobante ya pagado).
    Anular,
    Aprobar
}

public enum TipoComprobanteFE
{
    Factura,
    NotaCredito,
    NotaDebito
}

public enum EstadoElectronico
{
    NoRequerido,
    Pendiente,
    Aprobado,
    Rechazado
}

/// <summary>Letra de factura según la condición fiscal del cliente (AFIP RG 1361).</summary>
public enum LetraComprobante
{
    A,
    B,
    C
}

/// <summary>Documentos del ciclo de ventas. Un mismo repositorio conserva la trazabilidad.</summary>
public enum TipoDocumento
{
    Presupuesto,
    Pedido,
    Remito
}

public enum EstadoDocumento
{
    Vigente,
    Aceptado,
    Rechazado,
    Pendiente,
    Facturado,
    Anulado
}

public enum MedioPago
{
    Efectivo,
    Transferencia,
    TarjetaCredito,
    TarjetaDebito,
    Cheque,
    MercadoPago,
    Otro
}

public enum TipoMovimientoCaja
{
    Apertura,
    Ingreso,
    Egreso,
    Arqueo,
    Cierre
}
