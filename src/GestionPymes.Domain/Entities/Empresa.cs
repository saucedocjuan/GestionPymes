using GestionPymes.Domain.Common;

namespace GestionPymes.Domain.Entities;

/// <summary>Empresa/tenant. No lleva EmpresaId: es la raíz de la partición.</summary>
public sealed class Empresa : Entity
{
    public string Nombre { get; set; } = string.Empty;
    public bool Activa { get; set; } = true;
}
