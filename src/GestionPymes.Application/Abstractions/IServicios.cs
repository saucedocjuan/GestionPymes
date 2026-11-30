using GestionPymes.Domain;

namespace GestionPymes.Application.Abstractions;

public interface ICurrentUser
{
    bool Autenticado { get; }
    int Id { get; }
    string Nombre { get; }
    Rol Rol { get; }
    /// <summary>Partición activa de la sesión (MULTI-01).</summary>
    int EmpresaId { get; }
    /// <summary>Clave provisoria pendiente de cambio (SEC-09).</summary>
    bool DebeCambiarPassword { get; }
}

public interface IClock
{
    DateTime Ahora { get; }
    DateTime Hoy => Ahora.Date;
}

public interface IPasswordHasher
{
    (string Salt, string Hash) Crear(string password);
    bool Verificar(string password, string salt, string hash);
    bool RequiereMigracion(string hash);
}
