using GestionPymes.Domain.Common;

namespace GestionPymes.Domain.Entities;

public sealed class Usuario : Entity
{
    public string NombreUsuario { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    public Rol Rol { get; set; } = Rol.Consulta;
    public string PasswordHash { get; set; } = string.Empty;
    public string Salt { get; set; } = string.Empty;
    public bool Activo { get; set; } = true;
    public bool DebeCambiarPassword { get; set; }
    public DateTime? UltimoAcceso { get; set; }

    // SEC-02: estado de bloqueo temporal tras intentos fallidos de inicio de sesión.
    public int IntentosFallidos { get; set; }
    public DateTime? BloqueadoHasta { get; set; }
    public DateTime? UltimoIntentoFallido { get; set; }
}
