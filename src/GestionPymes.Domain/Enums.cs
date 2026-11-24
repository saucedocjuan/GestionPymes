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
    Configuracion
}

public enum Accion
{
    Leer,
    Crear,
    Editar,
    Eliminar
}
