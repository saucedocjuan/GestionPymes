using GestionPymes.Domain.Common;

namespace GestionPymes.Domain.Entities;

public sealed class Proveedor : Entity
{
    public string RazonSocial { get; set; } = string.Empty;
    public string Documento { get; set; } = string.Empty;
    public string Telefono { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public bool Activo { get; set; } = true;
}
