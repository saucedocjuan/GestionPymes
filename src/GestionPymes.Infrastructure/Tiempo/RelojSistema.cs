using GestionPymes.Application.Abstractions;

namespace GestionPymes.Infrastructure.Tiempo;

public sealed class RelojSistema : IClock
{
    public DateTime Ahora => DateTime.Now;
}
