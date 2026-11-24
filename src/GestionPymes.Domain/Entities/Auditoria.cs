using GestionPymes.Domain.Common;

namespace GestionPymes.Domain.Entities;

/// <summary>Registro inmutable de quién hizo qué. No se edita ni se elimina desde la UI.</summary>
public sealed class Auditoria : Entity
{
    public DateTime Fecha { get; set; }
    public int? UsuarioId { get; set; }
    public string UsuarioNombre { get; set; } = string.Empty;
    public Modulo Modulo { get; set; }
    public Accion Accion { get; set; }
    public string Entidad { get; set; } = string.Empty;
    public int EntidadId { get; set; }
    public string Detalle { get; set; } = string.Empty;
}
