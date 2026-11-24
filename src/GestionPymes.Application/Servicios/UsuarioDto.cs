using GestionPymes.Domain;
using GestionPymes.Domain.Entities;

namespace GestionPymes.Application.Servicios;

/// <summary>
/// Proyección pública de un usuario (SEC-05/AUD-10). Nunca expone PasswordHash ni Salt.
/// </summary>
public sealed class UsuarioDto
{
    public int Id { get; set; }
    public string NombreUsuario { get; set; } = string.Empty;
    public string Nombre { get; set; } = string.Empty;
    public Rol Rol { get; set; }
    public bool Activo { get; set; }
    public bool DebeCambiarPassword { get; set; }
    public DateTime? UltimoAcceso { get; set; }

    public static UsuarioDto Desde(Usuario usuario) => new()
    {
        Id = usuario.Id,
        NombreUsuario = usuario.NombreUsuario,
        Nombre = usuario.Nombre,
        Rol = usuario.Rol,
        Activo = usuario.Activo,
        DebeCambiarPassword = usuario.DebeCambiarPassword,
        UltimoAcceso = usuario.UltimoAcceso
    };
}
