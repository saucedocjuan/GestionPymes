using GestionPymes.Application.Abstractions;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;
using GestionPymes.Domain.Repositories;

namespace GestionPymes.Application.Servicios;

public sealed class InventarioService : ServicioBase
{
    public InventarioService(IUnitOfWork uow, ICurrentUser usuario, IClock reloj) : base(uow, usuario, reloj) { }

    public IReadOnlyList<MovimientoStock> ListarMovimientos(int? productoId = null, DateTime? desde = null, DateTime? hasta = null) =>
        UoW.MovimientosStock.Listar()
            .Where(m => !productoId.HasValue || m.ProductoId == productoId.Value)
            .Where(m => !desde.HasValue || m.Fecha >= desde.Value.Date)
            .Where(m => !hasta.HasValue || m.Fecha < hasta.Value.Date.AddDays(1))
            .OrderByDescending(m => m.Fecha).ThenByDescending(m => m.Id).ToList();

    public Result Registrar(int productoId, TipoMovimientoStock tipo, decimal cantidad, string motivo, string documento)
    {
        var autorizacion = Autorizar(Modulo.Inventario, Accion.Crear);
        if (!autorizacion) return autorizacion;
        if (productoId <= 0) return Result.Fallo("Debe seleccionar un producto.");
        if (cantidad < 0 || (tipo != TipoMovimientoStock.Ajuste && cantidad == 0))
            return Result.Fallo("La cantidad debe ser mayor que cero.");

        try
        {
            MovimientosHelper.RegistrarMovimientoStock(UoW, productoId, tipo, cantidad,
                (motivo ?? string.Empty).Trim(), (documento ?? string.Empty).Trim(), Reloj.Ahora, UsuarioId);
            Auditar(Modulo.Inventario, Accion.Crear, "MovimientoStock", productoId,
                tipo + " " + cantidad.ToString("N2") + " · " + motivo);
            UoW.GuardarCambios();
            return Result.Ok();
        }
        catch (InvalidOperationException ex)
        {
            UoW.DescartarCambios();
            return Result.Fallo(ex.Message);
        }
    }
}
