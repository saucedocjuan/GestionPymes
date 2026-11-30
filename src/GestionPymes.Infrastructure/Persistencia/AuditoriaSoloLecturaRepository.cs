using GestionPymes.Domain.Entities;
using GestionPymes.Domain.Repositories;

namespace GestionPymes.Infrastructure.Persistencia;

/// <summary>
/// Espejo del backend PostgreSQL: permite agregar y leer, pero rechaza
/// actualizaciones y borrados de registros de auditoría (migración 007).
/// </summary>
internal sealed class AuditoriaSoloLecturaRepository(IRepository<Auditoria> origen) : IRepository<Auditoria>
{
    public Auditoria? Obtener(int id) => origen.Obtener(id);

    public IReadOnlyList<Auditoria> Listar() => origen.Listar();

    public Auditoria Agregar(Auditoria entidad) => origen.Agregar(entidad);

    public void Actualizar(Auditoria entidad) =>
        throw new InvalidOperationException("La auditoría es inmutable: no se puede modificar un registro.");

    public void Eliminar(int id) =>
        throw new InvalidOperationException("La auditoría es inmutable: no se puede eliminar un registro.");
}
