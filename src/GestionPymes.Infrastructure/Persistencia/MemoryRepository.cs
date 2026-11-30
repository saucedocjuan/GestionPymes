using System.Text.Json;
using GestionPymes.Domain.Common;
using GestionPymes.Domain.Repositories;

namespace GestionPymes.Infrastructure.Persistencia;

/// <summary>Repositorio en memoria con ID autoincremental. La BD se agrega al final del proyecto.</summary>
internal sealed class MemoryRepository<T> : IRepository<T> where T : Entity
{
    private readonly List<T> _elementos = new();
    private readonly bool _porEmpresa;

    internal MemoryRepository(bool porEmpresa = false) => _porEmpresa = porEmpresa;

    internal int SiguienteId { get; private set; } = 1;

    // Se devuelven copias: el repositorio se comporta como una BD, no como una
    // colección de referencias que el formulario puede mutar sin GuardarCambios.
    private bool Visible(T entidad) => !_porEmpresa || entidad.EmpresaId == ContextoEmpresa.Id;

    public T? Obtener(int id)
    {
        var encontrado = _elementos.FirstOrDefault(e => e.Id == id && Visible(e));
        return encontrado == null ? null : Clonar(encontrado);
    }

    public IReadOnlyList<T> Listar() => _elementos.Where(Visible).Select(Clonar).ToList();

    public Pagina<T> ListarPaginado(int numeroPagina = 1, int tamanoPagina = 50)
    {
        int numero = Math.Max(numeroPagina, 1);
        int tamano = Math.Clamp(tamanoPagina, 1, 500);
        var visibles = _elementos.Where(Visible).ToList();
        return new Pagina<T>(
            visibles.Skip((numero - 1) * tamano).Take(tamano).Select(Clonar).ToList(),
            numero, tamano, visibles.Count);
    }

    /// <summary>Solo para persistir el snapshot completo; el negocio nunca lo usa.</summary>
    internal IReadOnlyList<T> ListarTodos() => _elementos.Select(Clonar).ToList();

    public T Agregar(T entidad)
    {
        ArgumentNullException.ThrowIfNull(entidad);
        if (_porEmpresa) entidad.EmpresaId = ContextoEmpresa.Id;
        entidad.Id = SiguienteId++;
        _elementos.Add(Clonar(entidad));
        return entidad;
    }

    public void Actualizar(T entidad)
    {
        ArgumentNullException.ThrowIfNull(entidad);
        int indice = _elementos.FindIndex(e => e.Id == entidad.Id && Visible(e));
        if (indice < 0) throw new InvalidOperationException($"No existe {typeof(T).Name} con Id {entidad.Id}.");
        if (_porEmpresa) entidad.EmpresaId = ContextoEmpresa.Id;
        _elementos[indice] = Clonar(entidad);
        SiguienteId = Math.Max(SiguienteId, entidad.Id + 1);
    }

    public void Eliminar(int id)
    {
        var encontrado = _elementos.FirstOrDefault(e => e.Id == id && Visible(e));
        if (encontrado == null)
            throw new InvalidOperationException($"No existe {typeof(T).Name} con Id {id}.");
        _elementos.Remove(encontrado);
    }

    internal void Cargar(IEnumerable<T> elementos)
    {
        _elementos.Clear();
        foreach (var elemento in elementos)
        {
            if (_porEmpresa && elemento.EmpresaId <= 0) elemento.EmpresaId = ContextoEmpresa.Principal;
            _elementos.Add(Clonar(elemento));
            SiguienteId = Math.Max(SiguienteId, elemento.Id + 1);
        }
    }

    private static T Clonar(T entidad) =>
        JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(entidad))
        ?? throw new InvalidOperationException("No se pudo clonar la entidad.");
}
