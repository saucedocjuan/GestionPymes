using GestionPymes.Application.Abstractions;
using GestionPymes.Domain;
using GestionPymes.Domain.Entities;
using GestionPymes.Domain.Repositories;

namespace GestionPymes.Application.Servicios;

/// <summary>Consulta de auditoría. Sólo lectura, con permiso propio por módulo.</summary>
public sealed class AuditoriaService : ServicioBase
{
    public AuditoriaService(IUnitOfWork uow, ICurrentUser usuario, IClock reloj)
        : base(uow, usuario, reloj) { }

    public Result ExigirAcceso() => Autorizar(Modulo.Auditoria, Accion.Leer);

    public IReadOnlyList<Auditoria> Listar(DateTime? desde = null, DateTime? hasta = null,
        Modulo? modulo = null, string? texto = null)
    {
        if (!Autorizar(Modulo.Auditoria, Accion.Leer)) return Array.Empty<Auditoria>();

        var inicio = desde?.Date;
        var fin = hasta?.Date.AddDays(1);
        var busqueda = texto?.Trim();

        return UoW.Auditoria.Listar()
            .Where(a => !inicio.HasValue || a.Fecha >= inicio.Value)
            .Where(a => !fin.HasValue || a.Fecha < fin.Value)
            .Where(a => !modulo.HasValue || a.Modulo == modulo.Value)
            .Where(a => string.IsNullOrEmpty(busqueda)
                || a.UsuarioNombre.Contains(busqueda, StringComparison.OrdinalIgnoreCase)
                || a.Entidad.Contains(busqueda, StringComparison.OrdinalIgnoreCase)
                || a.Detalle.Contains(busqueda, StringComparison.OrdinalIgnoreCase)
                || a.Modulo.ToString().Contains(busqueda, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(a => a.Fecha)
            .ThenByDescending(a => a.Id)
            .ToList();
    }
}
