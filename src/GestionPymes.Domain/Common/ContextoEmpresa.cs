using System.Threading;

namespace GestionPymes.Domain.Common;

/// <summary>
/// Empresa activa de la unidad de trabajo. Se guarda en AsyncLocal para que
/// peticiones concurrentes de la API no se contaminen entre sí, y por defecto
/// apunta a la empresa 1, que conserva todos los datos anteriores a esta versión.
/// </summary>
public static class ContextoEmpresa
{
    public const int Principal = 1;

    private static readonly AsyncLocal<int> Empresa = new();

    public static int Id
    {
        get => Empresa.Value <= 0 ? Principal : Empresa.Value;
        set => Empresa.Value = value <= 0 ? Principal : value;
    }

    public static void Restablecer() => Empresa.Value = Principal;
}
