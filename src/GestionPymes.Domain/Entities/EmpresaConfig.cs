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
    public int PuntoVenta { get; set; } = 1;
    public string CuentaVentas { get; set; } = "Ventas";
    public string CuentaCompras { get; set; } = "Compras";
    public string CuentaIva { get; set; } = "IVA Fiscal";
    public string CuentaCaja { get; set; } = "Caja";
    public int DiasVencimiento { get; set; } = 30;
    public bool ElectronicoActivo { get; set; }
    public bool ElectronicoModoSimulado { get; set; } = true;
    public string CertificadoPath { get; set; } = string.Empty;
    public string CuitFacturador { get; set; } = string.Empty;

    /// <summary>Nombres de módulos activos separados por comas. Vacío = todos.</summary>
    public string ModulosActivos { get; set; } = string.Empty;
}
