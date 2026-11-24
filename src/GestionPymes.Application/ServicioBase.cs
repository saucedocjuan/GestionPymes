using GestionPymes.Application.Abstractions;
using GestionPymes.Application.Authorization;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;
using GestionPymes.Domain.Repositories;

namespace GestionPymes.Application;

public abstract class ServicioBase
{
    protected readonly IUnitOfWork UoW;
    protected readonly ICurrentUser Usuario;
    protected readonly IClock Reloj;

    protected ServicioBase(IUnitOfWork uow, ICurrentUser usuario, IClock reloj)
    {
        UoW = uow;
        Usuario = usuario;
        Reloj = reloj;
    }

    /// <summary>
    /// SEC-09: una clave temporal no habilita el resto del sistema aunque la UI
    /// se salte el formulario de cambio. Sólo se permite la gestión de usuarios;
    /// `CambiarMiPassword` opera directamente y limpia el flag.
    /// </summary>
    protected Result Autorizar(Modulo modulo, Accion accion)
    {
        if (Usuario.DebeCambiarPassword && modulo != Modulo.Usuarios)
            return Result.Fallo("Debe cambiar la contraseña temporal antes de operar.");
        return Permisos.Exigir(Usuario, modulo, accion);
    }

    protected static decimal R2(decimal valor) => Math.Round(valor, 2, MidpointRounding.AwayFromZero);

    protected int? UsuarioId => Usuario.Autenticado ? Usuario.Id : null;

    /// <summary>Deja constancia antes de GuardarCambios; comparte la misma transacción.</summary>
    protected void Auditar(Modulo modulo, Accion accion, string entidad, int entidadId, string detalle) =>
        UoW.Auditoria.Agregar(new Auditoria
        {
            Fecha = Reloj.Ahora,
            UsuarioId = UsuarioId,
            UsuarioNombre = Usuario.Nombre,
            Modulo = modulo,
            Accion = accion,
            Entidad = entidad,
            EntidadId = entidadId,
            Detalle = detalle.Length <= 500 ? detalle : detalle[..500]
        });
}
