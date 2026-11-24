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
    Actualizaciones
}

public enum Accion
{
    Leer,
    Crear,
    Editar,
    Eliminar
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
