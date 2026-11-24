using GestionPymes.Domain.Common;

namespace GestionPymes.Domain.Entities;

public sealed class EmpresaConfig : Entity
{
    public string Nombre { get; set; } = "Mi Empresa";
    public string Cuit { get; set; } = string.Empty;
    public string Direccion { get; set; } = string.Empty;
    public string Telefono { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string SimboloMoneda { get; set; } = "$";
    public decimal AlicuotaIva { get; set; } = 21m;
}
