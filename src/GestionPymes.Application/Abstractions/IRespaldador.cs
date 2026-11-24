namespace GestionPymes.Application.Abstractions;

/// <summary>Respaldos verificables. La implementación usa pg_dump/pg_restore oficiales.</summary>
public interface IRespaldador
{
    string Crear(string? archivo = null, int timeoutSegundos = 120);
    void Verificar(string archivo);
    void Restaurar(string archivo, int timeoutSegundos = 600);
}
