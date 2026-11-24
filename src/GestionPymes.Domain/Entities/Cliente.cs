using GestionPymes.Domain.Common;

namespace GestionPymes.Domain.Entities;

public sealed class Cliente : Entity
{
    public string RazonSocial { get; set; } = string.Empty;
    public string Documento { get; set; } = string.Empty;
    public string Telefono { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string CondicionIva { get; set; } = "Consumidor Final";
    public decimal LimiteCredito { get; set; }
    public bool Activo { get; set; } = true;
}
