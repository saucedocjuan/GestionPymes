using GestionPymes.Domain;
using GestionPymes.Domain.Entities;
using GestionPymes.Domain.Repositories;

namespace GestionPymes.Application.Servicios;

/// <summary>
/// Operaciones contables compartidas por facturas, compras y cuentas.
/// Todo asiento lleva su contramovimiento; nunca se agrega un crédito "a ojo".
/// </summary>
public static class MovimientosHelper
{
    public static decimal Saldo(IUnitOfWork uow, TipoCuenta tipo, int entidadId) =>
        R2(uow.MovimientosCuenta.Listar()
            .Where(m => m.Tipo == tipo && m.EntidadId == entidadId)
            .Sum(m => m.Debito - m.Credito));

    public static MovimientoCuenta Agregar(IUnitOfWork uow, TipoCuenta tipo, int entidadId,
        DateTime fecha, string concepto, decimal debito, decimal credito, string comprobante,
        string formaPago, int? usuarioId)
    {
        var saldo = R2(Saldo(uow, tipo, entidadId) + debito - credito);
        var movimiento = new MovimientoCuenta
        {
            Tipo = tipo, EntidadId = entidadId, Fecha = fecha.Date, Concepto = concepto,
            Debito = R2(debito), Credito = R2(credito), Saldo = saldo,
            Comprobante = comprobante, FormaPago = formaPago, UsuarioId = usuarioId
        };
        uow.MovimientosCuenta.Agregar(movimiento);
        return movimiento;
    }

    /// <summary>Revierte todos los asientos de un comprobante, dejando su neto en cero.</summary>
    public static void RevertirComprobante(IUnitOfWork uow, TipoCuenta tipo, int entidadId, string comprobante, int? usuarioId)
    {
        var originales = uow.MovimientosCuenta.Listar()
            .Where(m => m.Tipo == tipo && m.EntidadId == entidadId && m.Comprobante == comprobante)
            .OrderByDescending(m => m.Id)
            .ToList();

        foreach (var original in originales)
        {
            Agregar(uow, tipo, entidadId, original.Fecha,
                "Reversión por anulación de " + comprobante,
                credito: original.Debito, debito: original.Credito,
                comprobante: comprobante + "-ANU",
                formaPago: original.FormaPago, usuarioId: usuarioId);
        }
    }

    public static void RegistrarMovimientoStock(IUnitOfWork uow, int productoId,
        TipoMovimientoStock tipo, decimal cantidad, string motivo, string documento, DateTime fecha, int? usuarioId)
    {
        var producto = uow.Productos.ObtenerBloqueado(productoId)
            ?? throw new InvalidOperationException("No se encontró el producto.");

        var anterior = R2(producto.Stock);
        var posterior = R2(tipo switch
        {
            TipoMovimientoStock.Entrada => anterior + cantidad,
            TipoMovimientoStock.Salida => anterior - cantidad,
            _ => cantidad
        });

        if (posterior < 0)
            throw new InvalidOperationException($"Stock insuficiente en '{producto.Nombre}'. Disponible: {anterior:N2}.");

        producto.Stock = posterior;
        uow.Productos.Actualizar(producto);
        uow.MovimientosStock.Agregar(new MovimientoStock
        {
            ProductoId = productoId, Fecha = fecha, Tipo = tipo, Cantidad = R2(cantidad),
            StockAnterior = anterior, StockPosterior = posterior, Motivo = motivo,
            Documento = documento, UsuarioId = usuarioId
        });
    }

    private static decimal R2(decimal valor) => Math.Round(valor, 2, MidpointRounding.AwayFromZero);
}
