using System.Text.Json;
using GestionPymes.Domain.Common;
using GestionPymes.Domain.Repositories;

namespace GestionPymes.Infrastructure.Persistencia;

/// <summary>Repositorio en memoria con ID autoincremental. La BD se agrega al final del proyecto.</summary>
internal sealed class MemoryRepository<T> : IRepository<T> where T : Entity
{
    private readonly List<T> _elementos = new();

    internal int SiguienteId { get; private set; } = 1;

    // Se devuelven copias: el repositorio se comporta como una BD, no como una
    // colección de referencias que el formulario puede mutar sin GuardarCambios.
    public T? Obtener(int id)
    {
        var encontrado = _elementos.FirstOrDefault(e => e.Id == id);
        return encontrado == null ? null : Clonar(encontrado);
    }

    public IReadOnlyList<T> Listar() => _elementos.Select(Clonar).ToList();

    public T Agregar(T entidad)
    {
        ArgumentNullException.ThrowIfNull(entidad);
        entidad.Id = SiguienteId++;
        _elementos.Add(Clonar(entidad));
        return entidad;
    }

    public void Actualizar(T entidad)
    {
        ArgumentNullException.ThrowIfNull(entidad);
        int indice = _elementos.FindIndex(e => e.Id == entidad.Id);
        if (indice < 0) throw new InvalidOperationException($"No existe {typeof(T).Name} con Id {entidad.Id}.");
        _elementos[indice] = Clonar(entidad);
        SiguienteId = Math.Max(SiguienteId, entidad.Id + 1);
    }

    public void Eliminar(int id)
    {
        if (_elementos.RemoveAll(e => e.Id == id) == 0)
            throw new InvalidOperationException($"No existe {typeof(T).Name} con Id {id}.");
    }

    internal void Cargar(IEnumerable<T> elementos)
    {
        _elementos.Clear();
        foreach (var elemento in elementos)
        {
            _elementos.Add(Clonar(elemento));
            SiguienteId = Math.Max(SiguienteId, elemento.Id + 1);
        }
    }

    private static T Clonar(T entidad) =>
        JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(entidad))
        ?? throw new InvalidOperationException("No se pudo clonar la entidad.");
}
