using GestionPymes.Domain.Common;

namespace GestionPymes.Domain.Repositories;

public interface IRepository<T> where T : Entity
{
    T? Obtener(int id);

    /// <summary>Lectura con bloqueo de fila cuando el almacén lo soporta (PostgreSQL: FOR UPDATE).</summary>
    T? ObtenerBloqueado(int id) => Obtener(id);

    IReadOnlyList<T> Listar();
    T Agregar(T entidad);
    void Actualizar(T entidad);
    void Eliminar(int id);
}
