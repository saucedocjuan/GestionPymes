using GestionPymes.Application.Abstractions;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;
using GestionPymes.Domain.Repositories;

namespace GestionPymes.Application.Servicios;

/// <summary>Cuentas corrientes de clientes y proveedores.</summary>
public sealed class CuentaService : ServicioBase
{
    public CuentaService(IUnitOfWork uow, ICurrentUser usuario, IClock reloj) : base(uow, usuario, reloj) { }

    public IReadOnlyList<MovimientoCuenta> Listar(TipoCuenta tipo, int? entidadId = null,
        DateTime? desde = null, DateTime? hasta = null) =>
        UoW.MovimientosCuenta.Listar()
            .Where(m => m.Tipo == tipo && (!entidadId.HasValue || m.EntidadId == entidadId.Value))
            .Where(m => !desde.HasValue || m.Fecha.Date >= desde.Value.Date)
            .Where(m => !hasta.HasValue || m.Fecha < hasta.Value.Date.AddDays(1))
            .OrderByDescending(m => m.Fecha).ThenByDescending(m => m.Id).ToList();

    public decimal Saldo(TipoCuenta tipo, int entidadId) => MovimientosHelper.Saldo(UoW, tipo, entidadId);

    public Result Registrar(TipoCuenta tipo, int entidadId, decimal monto, string concepto, string formaPago,
        bool esCredito, string? comprobante = null)
    {
        var autorizacion = Autorizar(Modulo.Cuentas, Accion.Crear);
        if (!autorizacion) return autorizacion;

        bool existe = tipo == TipoCuenta.Cliente
            ? UoW.Clientes.Obtener(entidadId) != null
            : UoW.Proveedores.Obtener(entidadId) != null;
        if (!existe) return Result.Fallo("Debe seleccionar una entidad válida.");
        if (monto <= 0) return Result.Fallo("El monto debe ser mayor que cero.");
        if (string.IsNullOrWhiteSpace(concepto)) return Result.Fallo("El concepto es obligatorio.");

        comprobante = string.IsNullOrWhiteSpace(comprobante)
            ? "AJ-" + Reloj.Ahora.ToString("yyyyMMddHHmmss")
            : comprobante.Trim();
        MovimientosHelper.Agregar(UoW, tipo, entidadId, Reloj.Hoy, concepto.Trim(),
            debito: esCredito ? 0m : monto, credito: esCredito ? monto : 0m,
            comprobante: comprobante, formaPago: formaPago, usuarioId: UsuarioId);
        Auditar(Modulo.Cuentas, Accion.Crear, tipo.ToString(), entidadId,
            (esCredito ? "Cobro " : "Pago ") + monto.ToString("C2") + " · " + concepto);
        UoW.GuardarCambios();
        return Result.Ok();
    }
}
