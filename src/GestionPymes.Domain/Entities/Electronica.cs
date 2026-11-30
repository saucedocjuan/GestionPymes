using GestionPymes.Domain.Common;

namespace GestionPymes.Domain.Entities;

/// <summary>Comprobante electrónico (factura, nota de crédito o nota de débito).</summary>
public sealed class ComprobanteElectronico : Entity
{
    public TipoComprobanteFE Tipo { get; set; } = TipoComprobanteFE.Factura;
    public LetraComprobante Letra { get; set; } = LetraComprobante.A;
    public int? FacturaId { get; set; }
    public int? ComprobanteOrigenId { get; set; }
    public int PuntoVenta { get; set; } = 1;
    public long Numero { get; set; }
    public DateTime Fecha { get; set; } = DateTime.Today;
    public string DocumentoCliente { get; set; } = string.Empty;
    public string CuitEmisor { get; set; } = string.Empty;
    public string CuitCliente { get; set; } = string.Empty;
    public string RazonSocialCliente { get; set; } = string.Empty;
    public decimal Importe { get; set; }
    public decimal TotalIva { get; set; }
    public string? CAE { get; set; }
    public DateTime? CAEFchVto { get; set; }
    public string? QR { get; set; }
    public EstadoElectronico Estado { get; set; } = EstadoElectronico.Pendiente;
    public string Motivo { get; set; } = string.Empty;
    public string RequestJson { get; set; } = string.Empty;
    public string ResponseJson { get; set; } = string.Empty;
}
