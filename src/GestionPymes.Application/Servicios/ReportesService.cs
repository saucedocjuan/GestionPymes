using GestionPymes.Application.Abstractions;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;
using GestionPymes.Domain.Repositories;

namespace GestionPymes.Application.Servicios;

public sealed class ReportesService : ServicioBase
{
    public ReportesService(IUnitOfWork uow, ICurrentUser usuario, IClock reloj) : base(uow, usuario, reloj) { }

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
        UoW.Productos.Listar().Where(p => p.Activo && p.Stock <= p.StockMinimo)
            .OrderBy(p => p.Stock).Select(p => (p.Codigo, p.Nombre, p.Stock, p.StockMinimo)).ToList();

    public IReadOnlyList<ClienteSaldo> Saldos(TipoCuenta tipo)
    {
        var entidades = tipo == TipoCuenta.Cliente
            ? UoW.Clientes.Listar().Select(c => (c.Id, c.RazonSocial)).ToList()
            : UoW.Proveedores.Listar().Select(p => (p.Id, p.RazonSocial)).ToList();
        return entidades.Select(e => new ClienteSaldo(e.Id, e.RazonSocial, MovimientosHelper.Saldo(UoW, tipo, e.Id)))
            .OrderByDescending(s => Math.Abs(s.Saldo)).ToList();
    }

    public sealed record ClienteSaldo(int Id, string Nombre, decimal Saldo);
}
