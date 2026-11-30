using GestionPymes.Application.Abstractions;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;
using GestionPymes.Domain.Repositories;

namespace GestionPymes.Application.Servicios;

/// <summary>
/// Exportación general: produce tabulas homogéneas para CSV, XLSX o PDF. La
/// autorización se comprueba por módulo de origen, no por el destino del archivo.
/// </summary>
public sealed class ExportacionService : ServicioBase
{
    public sealed class Tabla
    {
        public string Nombre { get; set; } = string.Empty;
        public IReadOnlyList<string> Columnas { get; set; } = Array.Empty<string>();
        public IReadOnlyList<IReadOnlyList<object?>> Filas { get; set; } =
            Array.Empty<IReadOnlyList<object?>>();
    }

    private static readonly Modulo[] ModulosExportables =
    {
        Modulo.Clientes, Modulo.Proveedores, Modulo.Productos, Modulo.Inventario,
        Modulo.Facturacion, Modulo.Compras, Modulo.Cuentas, Modulo.Contabilidad,
        Modulo.Tesoreria, Modulo.Sucursales, Modulo.Auditoria
    };

    public ExportacionService(IUnitOfWork uow, ICurrentUser usuario, IClock reloj)
        : base(uow, usuario, reloj) { }

    public IReadOnlyList<Modulo> ModulosDisponibles() => ModulosExportables
        .Where(m => Autorizar(m, Accion.Leer))
        .ToList();

    public Tabla Obtener(Modulo modulo)
    {
        var autorizacion = Autorizar(modulo, Accion.Leer);
        if (!autorizacion)
            return new Tabla { Nombre = modulo.ToString() };

        return modulo switch
        {
            Modulo.Clientes => Crear("Clientes",
                new[] { "Id", "Razón social", "Documento", "Teléfono", "Email", "Condición IVA", "Límite", "Activo" },
                UoW.Clientes.Listar().Select(c => new object?[]
                {
                    c.Id, c.RazonSocial, c.Documento, c.Telefono, c.Email, c.CondicionIva, c.LimiteCredito, c.Activo
                })),
            Modulo.Proveedores => Crear("Proveedores",
                new[] { "Id", "Razón social", "Documento", "Teléfono", "Email", "Activo" },
                UoW.Proveedores.Listar().Select(p => new object?[]
                {
                    p.Id, p.RazonSocial, p.Documento, p.Telefono, p.Email, p.Activo
                })),
            Modulo.Productos => Crear("Productos",
                new[] { "Id", "Código", "Nombre", "Descripción", "Precio compra", "Precio venta", "Stock", "Mínimo", "IVA", "Activo" },
                UoW.Productos.Listar().Select(p => new object?[]
                {
                    p.Id, p.Codigo, p.Nombre, p.Descripcion, p.PrecioCompra, p.PrecioVenta,
                    p.Stock, p.StockMinimo, p.AlicuotaIva, p.Activo
                })),
            Modulo.Inventario => Crear("Movimientos de stock",
                new[] { "Id", "Fecha", "Producto", "Tipo", "Cantidad", "Anterior", "Posterior", "Motivo", "Documento" },
                UoW.MovimientosStock.Listar().Select(m => new object?[]
                {
                    m.Id, m.Fecha, m.ProductoId, m.Tipo.ToString(), m.Cantidad,
                    m.StockAnterior, m.StockPosterior, m.Motivo, m.Documento
                })),
            Modulo.Facturacion => Crear("Facturas",
                new[] { "Id", "Número", "Fecha", "Cliente", "Subtotal", "IVA", "Total", "Estado", "Medio de pago" },
                UoW.Facturas.Listar().Select(f => new object?[]
                {
                    f.Id, f.Numero, f.Fecha, f.ClienteNombre, f.Subtotal, f.TotalIva, f.Total,
                    f.Estado.ToString(), f.MedioPago.ToString()
                })),
            Modulo.Compras => Crear("Compras",
                new[] { "Id", "Número", "Fecha", "Proveedor", "Subtotal", "IVA", "Total", "Estado", "Medio de pago" },
                UoW.Compras.Listar().Select(c => new object?[]
                {
                    c.Id, c.Numero, c.Fecha, c.ProveedorNombre, c.Subtotal, c.TotalIva, c.Total,
                    c.Estado.ToString(), c.MedioPago.ToString()
                })),
            Modulo.Cuentas => Crear("Movimientos de cuentas",
                new[] { "Id", "Fecha", "Tipo", "Entidad", "Concepto", "Débito", "Crédito", "Saldo", "Comprobante" },
                UoW.MovimientosCuenta.Listar().Select(m => new object?[]
                {
                    m.Id, m.Fecha, m.Tipo.ToString(), m.EntidadId, m.Concepto, m.Debito, m.Credito,
                    m.Saldo, m.Comprobante
                })),
            Modulo.Contabilidad => Crear("Asientos",
                new[] { "Id", "Fecha", "Número", "Concepto", "Origen", "OrigenId", "Balanceado" },
                UoW.Asientos.Listar().Select(a => new object?[]
                {
                    a.Id, a.Fecha, a.Numero, a.Concepto, a.Origen, a.OrigenId, a.Balanceado
                })),
            Modulo.Tesoreria => Crear("Movimientos de caja",
                new[] { "Id", "Fecha", "Caja", "Tipo", "Monto", "Concepto", "Comprobante" },
                UoW.MovimientosCaja.Listar().Select(m => new object?[]
                {
                    m.Id, m.Fecha, m.CajaId, m.Tipo.ToString(), m.Monto, m.Concepto, m.Comprobante
                })),
            Modulo.Sucursales => Crear("Sucursales",
                new[] { "Id", "Código", "Nombre", "Activa", "Última sincronización" },
                UoW.Sucursales.Listar().Select(s => new object?[]
                {
                    s.Id, s.Codigo, s.Nombre, s.Activo, s.UltimaSincronizacion
                })),
            Modulo.Auditoria => Crear("Auditoría",
                new[] { "Id", "Fecha", "Usuario", "Módulo", "Acción", "Entidad", "Id entidad", "Detalle" },
                UoW.Auditoria.Listar().Select(a => new object?[]
                {
                    a.Id, a.Fecha, a.UsuarioNombre, a.Modulo.ToString(), a.Accion.ToString(),
                    a.Entidad, a.EntidadId, a.Detalle
                })),
            _ => new Tabla { Nombre = modulo.ToString() }
        };
    }

    private static Tabla Crear(string nombre, IReadOnlyList<string> columnas,
        IEnumerable<object?[]> filas) => new()
    {
        Nombre = nombre,
        Columnas = columnas,
        Filas = filas.Select(f => (IReadOnlyList<object?>)f).ToList()
    };
}
