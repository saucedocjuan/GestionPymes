using System.ComponentModel;

namespace GestionPymes.Domain.Common;

public abstract class Entity
{
    public int Id { get; set; }

    /// <summary>Partición de datos (MULTI-01). No se muestra en grillas ni formularios.</summary>
    [Browsable(false)]
    public int EmpresaId { get; set; } = ContextoEmpresa.Principal;
}
