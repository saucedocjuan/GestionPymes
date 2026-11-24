using System.Text.Json;
using GestionPymes.Application.Abstractions;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;
using GestionPymes.Domain.Repositories;

namespace GestionPymes.Application.Servicios;

public sealed class ReportesService : ServicioBase
{
    private readonly CuentaService _cuentas;

    public ReportesService(IUnitOfWork uow, ICurrentUser usuario, IClock reloj,
        CuentaService? cuentas = null) : base(uow, usuario, reloj) =>
        _cuentas = cuentas ?? new CuentaService(uow, usuario, reloj);

    public sealed class Resumen
    {
        public decimal Ventas { get; set; }
        public decimal Compras { get; set; }
        public decimal Cobros { get; set; }
        public decimal Pagos { get; set; }
        public int Facturas { get; set; }
        public int ComprasCount { get; set; }
        public int ProductosStockBajo { get; set; }
    }

    public Result ExigirAcceso() => Autorizar(Modulo.Reportes, Accion.Leer);

    public Resumen ResumenPeriodo(DateTime desde, DateTime hasta)
    {
        if (!Autorizar(Modulo.Reportes, Accion.Leer)) return new Resumen();
        var facturas = UoW.Facturas.Listar().Where(f =>
            f.Fecha >= desde.Date && f.Fecha < hasta.Date.AddDays(1) && f.Estado != EstadoComprobante.Anulada).ToList();
        var compras = UoW.Compras.Listar().Where(c =>
            c.Fecha >= desde.Date && c.Fecha < hasta.Date.AddDays(1) && c.Estado != EstadoComprobante.Anulada).ToList();
        var movimientos = UoW.MovimientosCuenta.Listar().Where(m =>
            m.Fecha >= desde.Date && m.Fecha < hasta.Date.AddDays(1)).ToList();

        return new Resumen
        {
            Ventas = R2(facturas.Sum(f => f.Total)),
            Compras = R2(compras.Sum(c => c.Total)),
            Cobros = R2(movimientos.Where(m => m.Tipo == TipoCuenta.Cliente).Sum(m => m.Credito)),
            Pagos = R2(movimientos.Where(m => m.Tipo == TipoCuenta.Proveedor).Sum(m => m.Debito)),
            Facturas = facturas.Count,
            ComprasCount = compras.Count,
            ProductosStockBajo = UoW.Productos.Listar().Count(p => p.Activo && p.Stock <= p.StockMinimo)
        };
    }

    public IReadOnlyList<(string Codigo, string Nombre, decimal Stock, decimal Minimo)> StockBajo() =>
        !Autorizar(Modulo.Reportes, Accion.Leer) ? Array.Empty<(string, string, decimal, decimal)>() :
        UoW.Productos.Listar().Where(p => p.Activo && p.Stock <= p.StockMinimo)
            .OrderBy(p => p.Stock).Select(p => (p.Codigo, p.Nombre, p.Stock, p.StockMinimo)).ToList();

    public IReadOnlyList<ClienteSaldo> Saldos(TipoCuenta tipo)
    {
        if (!Autorizar(Modulo.Reportes, Accion.Leer)) return Array.Empty<ClienteSaldo>();
        var entidades = tipo == TipoCuenta.Cliente
            ? UoW.Clientes.Listar().Select(c => (c.Id, c.RazonSocial)).ToList()
            : UoW.Proveedores.Listar().Select(p => (p.Id, p.RazonSocial)).ToList();
        return entidades.Select(e => new ClienteSaldo(e.Id, e.RazonSocial, MovimientosHelper.Saldo(UoW, tipo, e.Id)))
            .OrderByDescending(s => Math.Abs(s.Saldo)).ToList();
    }

    public sealed record ClienteSaldo(int Id, string Nombre, decimal Saldo);

    public sealed record Kpi(string Nombre, decimal Valor, string Detalle)
    {
        public Kpi() : this(string.Empty, 0m, string.Empty) { }
    }

    public sealed record VentaProducto(string Codigo, string Nombre, decimal Cantidad,
        decimal Facturado, decimal Costo, decimal Margen)
    {
        public VentaProducto() : this(string.Empty, string.Empty, 0m, 0m, 0m, 0m) { }
    }

    public IReadOnlyList<Kpi> Kpis(DateTime desde, DateTime hasta)
    {
        var autorizacion = Autorizar(Modulo.Reportes, Accion.Leer);
        if (!autorizacion || desde.Date > hasta.Date) return Array.Empty<Kpi>();

        var facturas = UoW.Facturas.Listar().Where(f =>
            f.Fecha >= desde.Date && f.Fecha < hasta.Date.AddDays(1) && f.Estado != EstadoComprobante.Anulada).ToList();
        var compras = UoW.Compras.Listar().Where(c =>
            c.Fecha >= desde.Date && c.Fecha < hasta.Date.AddDays(1) && c.Estado != EstadoComprobante.Anulada).ToList();
        var movimientos = UoW.MovimientosCuenta.Listar().Where(m =>
            m.Fecha >= desde.Date && m.Fecha < hasta.Date.AddDays(1)).ToList();
        var productos = UoW.Productos.Listar().ToDictionary(p => p.Id, p => p);

        // Subtotal ya viene neto de descuento desde FacturaService; restarlo
        // otra vez subestimaba ventas, margen, ticket y libro IVA (AUD-05).
        decimal ventas = R2(facturas.Sum(f => f.Subtotal));
        decimal costo = 0m;
        foreach (var item in facturas.SelectMany(f => f.Items))
        {
            if (item.ProductoId is int id && productos.TryGetValue(id, out var producto))
                costo += item.Cantidad * producto.PrecioCompra;
        }
        decimal margen = R2(ventas - R2(costo));
        int stockBajo = UoW.Productos.Listar().Count(p => p.Activo && p.Stock <= p.StockMinimo);
        decimal ticket = facturas.Count == 0 ? 0m : R2(ventas / facturas.Count);

        return new[]
        {
            new Kpi("Ventas netas", ventas, facturas.Count + " facturas"),
            new Kpi("Margen bruto", margen, "Costo " + R2(costo).ToString("C2")),
            new Kpi("Morosidad", MorosidadHasta(hasta),
                "Comprobantes vencidos al " + hasta.Date.ToString("d")),
            new Kpi("Stock bajo", stockBajo, "Productos bajo el mínimo"),
            new Kpi("Ticket promedio", ticket, "Ventas netas por factura"),
            new Kpi("Compras", R2(compras.Sum(c => c.Total)), compras.Count + " compras"),
            new Kpi("Cobros", R2(movimientos.Where(m => m.Tipo == TipoCuenta.Cliente).Sum(m => m.Credito)), "Cuentas de clientes"),
            new Kpi("Pagos", R2(movimientos.Where(m => m.Tipo == TipoCuenta.Proveedor).Sum(m => m.Debito)), "Cuentas de proveedores")
        };
    }

    public IReadOnlyList<VentaProducto> VentasPorProducto(DateTime desde, DateTime hasta)
    {
        var autorizacion = Autorizar(Modulo.Reportes, Accion.Leer);
        if (!autorizacion || desde.Date > hasta.Date) return Array.Empty<VentaProducto>();

        var productos = UoW.Productos.Listar().ToDictionary(p => p.Id, p => p);
        var items = UoW.Facturas.Listar()
            .Where(f => f.Fecha >= desde.Date && f.Fecha < hasta.Date.AddDays(1) && f.Estado != EstadoComprobante.Anulada)
            .SelectMany(f => f.Items)
            .ToList();

        return items.GroupBy(i => i.ProductoId ?? 0)
            .Select(g =>
            {
                var producto = g.Key != 0 && productos.TryGetValue(g.Key, out var p) ? p : null;
                var primero = g.First();
                decimal cantidad = R2(g.Sum(i => i.Cantidad));
                decimal facturado = R2(g.Sum(i => i.Subtotal));
                decimal costo = R2(g.Sum(i => i.ProductoId is int id && productos.TryGetValue(id, out var prod)
                    ? i.Cantidad * prod.PrecioCompra : 0m));
                return new VentaProducto(
                    producto?.Codigo ?? primero.Codigo,
                    producto?.Nombre ?? primero.Descripcion,
                    cantidad, facturado, costo, R2(facturado - costo));
            })
            .OrderByDescending(v => v.Facturado).ToList();
    }

    public Result GuardarReporte(string nombre, Modulo modulo, string filtrosJson)
    {
        var autorizacion = Autorizar(Modulo.Reportes, Accion.Crear);
        if (!autorizacion) return autorizacion;

        nombre = (nombre ?? string.Empty).Trim();
        if (nombre.Length == 0) return Result.Fallo("El nombre del reporte es obligatorio.");

        filtrosJson = string.IsNullOrWhiteSpace(filtrosJson) ? "{}" : filtrosJson.Trim();
        try
        {
            using var documento = JsonDocument.Parse(filtrosJson);
            if (documento.RootElement.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array))
                return Result.Fallo("Los filtros deben ser un objeto JSON.");
        }
        catch (JsonException)
        {
            return Result.Fallo("Los filtros deben ser un JSON válido.");
        }

        var reporte = new ReporteGuardado
        {
            Nombre = nombre,
            Modulo = modulo,
            FiltrosJson = filtrosJson,
            UsuarioId = UsuarioId,
            Creado = Reloj.Hoy
        };
        try
        {
            UoW.ReportesGuardados.Agregar(reporte);
            Auditar(Modulo.Reportes, Accion.Crear, "ReporteGuardado", reporte.Id, nombre + " · " + modulo);
            UoW.GuardarCambios();
            return Result.Ok();
        }
        catch (InvalidOperationException ex)
        {
            UoW.DescartarCambios();
            return Result.Fallo(ex.Message);
        }
    }

    public Result EliminarReporte(int id)
    {
        var autorizacion = Autorizar(Modulo.Reportes, Accion.Editar);
        if (!autorizacion) return autorizacion;

        var reporte = UoW.ReportesGuardados.Obtener(id);
        if (reporte == null) return Result.Fallo("No se encontró el reporte guardado.");
        UoW.ReportesGuardados.Eliminar(id);
        Auditar(Modulo.Reportes, Accion.Editar, "ReporteGuardado", id, "Eliminado " + reporte.Nombre);
        UoW.GuardarCambios();
        return Result.Ok();
    }

    public IReadOnlyList<ReporteGuardado> ReportesGuardados()
    {
        var autorizacion = Autorizar(Modulo.Reportes, Accion.Leer);
        if (!autorizacion) return Array.Empty<ReporteGuardado>();
        return UoW.ReportesGuardados.Listar().OrderByDescending(r => r.Creado).ThenByDescending(r => r.Id).ToList();
    }

    /// <summary>
    /// AUD-06: suma saldos vencidos por comprobante/aplicación a una fecha dada.
    /// Antes se usaba el saldo global de la entidad y se descartaba todo si
    /// cualquier movimiento vencía en el futuro, ocultando deuda vencida.
    /// </summary>
    private decimal MorosidadHasta(DateTime hasta) =>
        R2(_cuentas.Morosidad(hasta).Sum(m => m.TotalVencido));
}
